using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Keymorra
{
    public static class LocalScanner
    {
        private sealed class ScanRoot
        {
            public string Path;
            public int MaxDepth;
            public bool AllowConfigFiles;
        }

        private sealed class ScanContext
        {
            public readonly object Sync = new object();
            public readonly Dictionary<string, ImportCandidate> ByFingerprint = new Dictionary<string, ImportCandidate>();
            public readonly Stopwatch Clock = Stopwatch.StartNew();
            public int Directories;
        }

        private static readonly Regex QuotedAssignment = new Regex(
            @"(?<![A-Za-z0-9_])(?:[""'](?<name>[A-Za-z][A-Za-z0-9_.-]{1,100})[""']|(?<name>[A-Za-z][A-Za-z0-9_.-]{1,100}))\s*[:=]\s*[""'](?<value>[^""'\r\n]{12,1024})[""']",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex EnvironmentLine = new Regex(
            @"(?m)^\s*(?:export\s+)?(?<name>[A-Za-z_][A-Za-z0-9_.-]{1,100})\s*=\s*(?<value>[^\s#;,]{12,1024})\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly string[] Placeholders = new string[]
        {
            "your_", "your-", "example", "replace", "change_me", "changeme", "placeholder",
            "dummy", "xxxx", "todo", "insert_", "process.env", "<api", "\u0024{", "{{ "
        };

        private static readonly string[] SkippedDirectories = new string[]
        {
            ".git", ".svn", ".hg", "node_modules", "vendor", "dist", "build", "bin", "obj",
            "packages", "__pycache__", ".venv", "venv", "env", ".tox", ".next", ".nuxt",
            "target", "coverage", "site-packages", ".gradle", ".idea", ".vscode-server"
        };

        public static PendingState Scan()
        {
            ScanContext context = new ScanContext();

            IDictionary environment = Environment.GetEnvironmentVariables();
            foreach (DictionaryEntry item in environment)
                AddEnvironment(context, Convert.ToString(item.Key), Convert.ToString(item.Value), "进程环境");

            ReadRegistryEnvironment(context, Registry.CurrentUser, @"Environment", "用户环境变量");
            ReadRegistryEnvironment(context, Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "系统环境变量");

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            List<ScanRoot> roots = new List<ScanRoot>();
            AddRoot(roots, Path.Combine(home, "Desktop"), 5, false);
            AddRoot(roots, Path.Combine(home, "Documents"), 5, false);
            AddRoot(roots, Path.Combine(home, "Downloads"), 4, false);
            AddRoot(roots, Path.Combine(home, ".config"), 5, true);
            AddRoot(roots, Path.Combine(home, ".cc-switch"), 4, true);
            AddRoot(roots, Path.Combine(home, ".workbuddy-key-fallback"), 4, true);
            AddRoot(roots, Path.Combine(home, ".codex"), 3, true);

            foreach (ScanRoot root in roots) ScanDirectory(context, root);

            PendingState pending = new PendingState();
            pending.ScannedAtUtc = DateTime.UtcNow.ToString("o");
            pending.Candidates = context.ByFingerprint.Values
                .OrderBy(delegate(ImportCandidate c) { return c.Provider; })
                .ThenBy(delegate(ImportCandidate c) { return c.Name; })
                .ToList();
            Log.Info("本机扫描完成，发现候选 " + pending.Candidates.Count + " 项，目录 " + context.Directories + " 个。");
            return pending;
        }

        private static void ReadRegistryEnvironment(ScanContext context, RegistryKey hive, string subKey, string source)
        {
            try
            {
                using (RegistryKey key = hive.OpenSubKey(subKey, false))
                {
                    if (key == null) return;
                    foreach (string name in key.GetValueNames())
                    {
                        object value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                        AddEnvironment(context, name, value as string, source);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("读取环境变量注册表失败。", ex);
            }
        }

        private static void AddEnvironment(ScanContext context, string name, string value, string source)
        {
            if (!IsSecretName(name) || !LooksLikeSecret(value)) return;
            string provider = InferProvider(name, String.Empty);
            AddCandidate(context, new ImportCandidate
            {
                Name = name.Trim(),
                Provider = provider,
                Key = value.Trim(),
                Source = source,
                Notes = "由本机扫描自动导入，可在原配置保持不变的情况下单独管理。",
                Fingerprint = Security.Fingerprint(value.Trim())
            });
        }

        private static void AddRoot(List<ScanRoot> roots, string path, int maxDepth, bool allowConfigFiles)
        {
            if (!String.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                roots.Add(new ScanRoot { Path = path, MaxDepth = maxDepth, AllowConfigFiles = allowConfigFiles });
        }

        private static void ScanDirectory(ScanContext context, ScanRoot root)
        {
            Queue<KeyValuePair<string, int>> queue = new Queue<KeyValuePair<string, int>>();
            queue.Enqueue(new KeyValuePair<string, int>(root.Path, 0));
            string excludedData = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keymorra"));

            while (queue.Count > 0 && context.Clock.ElapsedMilliseconds < 12000 && context.Directories < 5000)
            {
                KeyValuePair<string, int> current = queue.Dequeue();
                string directory = current.Key;
                int depth = current.Value;
                if (depth > root.MaxDepth) continue;
                try
                {
                    DirectoryInfo info = new DirectoryInfo(directory);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (directory.StartsWith(excludedData, StringComparison.OrdinalIgnoreCase)) continue;
                    context.Directories++;

                    foreach (string file in Directory.GetFiles(directory))
                    {
                        if (!IsCandidateFile(file, root.AllowConfigFiles)) continue;
                        ScanFile(context, file);
                        if (context.Clock.ElapsedMilliseconds >= 12000) break;
                    }

                    if (depth < root.MaxDepth)
                    {
                        foreach (string child in Directory.GetDirectories(directory))
                        {
                            string name = Path.GetFileName(child);
                            if (SkippedDirectories.Any(delegate(string skipped) {
                                return name.Equals(skipped, StringComparison.OrdinalIgnoreCase);
                            })) continue;
                            if (name.StartsWith(".venv", StringComparison.OrdinalIgnoreCase)) continue;
                            queue.Enqueue(new KeyValuePair<string, int>(child, depth + 1));
                        }
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
        }

        private static bool IsCandidateFile(string path, bool allowConfigFiles)
        {
            string name = Path.GetFileName(path);
            string lower = name.ToLowerInvariant();
            if (lower.Contains(".example") || lower.Contains(".sample") || lower.Contains(".template") ||
                lower.EndsWith(".lock") || lower.Contains("package-lock") || lower.Contains("pnpm-lock"))
                return false;
            if (lower == ".env" || lower.StartsWith(".env.") || lower == ".envrc" || lower.EndsWith(".env"))
                return true;
            if (lower.Contains("apikey") || lower.Contains("api-key") || lower.Contains("api_key") ||
                lower.StartsWith("credential") || lower.StartsWith("secret"))
                return IsTextConfigExtension(path);
            if (allowConfigFiles && lower.Contains("auth") && lower.EndsWith(".json")) return true;
            if (allowConfigFiles && IsTextConfigExtension(path)) return true;
            return false;
        }

        private static bool IsTextConfigExtension(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return extension == ".json" || extension == ".toml" || extension == ".yaml" || extension == ".yml" ||
                   extension == ".ini" || extension == ".conf" || extension == ".cfg" || extension == ".txt" ||
                   extension == ".env" || extension == "";
        }

        private static void ScanFile(ScanContext context, string path)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists || info.Length <= 0 || info.Length > 256 * 1024) return;
                if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0) return;
                string content = File.ReadAllText(path);
                MatchCollection quoted = QuotedAssignment.Matches(content);
                foreach (Match match in quoted) AddFileMatch(context, path, match.Groups["name"].Value, match.Groups["value"].Value);
                MatchCollection lines = EnvironmentLine.Matches(content);
                foreach (Match match in lines) AddFileMatch(context, path, match.Groups["name"].Value, match.Groups["value"].Value);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        private static void AddFileMatch(ScanContext context, string path, string name, string value)
        {
            if (!IsSecretName(name) || !LooksLikeSecret(value)) return;
            string provider = InferProvider(name, path);
            AddCandidate(context, new ImportCandidate
            {
                Name = name.Trim(),
                Provider = provider,
                Key = value.Trim(),
                Source = CompactPath(path),
                Notes = "从本机配置文件中自动扫描，原文件未改动。",
                Fingerprint = Security.Fingerprint(value.Trim())
            });
        }

        private static void AddCandidate(ScanContext context, ImportCandidate candidate)
        {
            if (String.IsNullOrEmpty(candidate.Fingerprint)) return;
            lock (context.Sync)
            {
                if (!context.ByFingerprint.ContainsKey(candidate.Fingerprint))
                    context.ByFingerprint[candidate.Fingerprint] = candidate;
            }
        }

        private static bool IsSecretName(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return false;
            string normalized = Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]", String.Empty);
            if (normalized.Contains("apikey") || normalized.EndsWith("apikeys")) return true;
            if (normalized.EndsWith("secretkey") || normalized.EndsWith("clientsecretkey")) return true;
            string[] providerTokens = new string[]
            {
                "openaitoken", "openaiaccesstoken", "anthropictoken", "deepseek", "geminitoken",
                "googletoken", "githubtoken", "huggingfacetoken", "hftoken", "replicatetoken",
                "verceltoken", "cloudflaretoken", "notiontoken", "slacktoken", "telegramtoken",
                "dashscopetoken", "moonshottoken", "minimaxtoken"
            };
            return providerTokens.Any(delegate(string fragment) { return normalized.Contains(fragment); });
        }

        private static bool LooksLikeSecret(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return false;
            string trimmed = value.Trim();
            if (trimmed.Length < 12 || trimmed.Length > 1024) return false;
            if (trimmed.Any(char.IsControl) || trimmed.Any(char.IsWhiteSpace)) return false;
            string lower = trimmed.ToLowerInvariant();
            if (lower.Contains("sk-xxxx") || lower.Contains("your_") || lower.Contains("your-") ||
                lower.Contains("replace") || lower.Contains("changeme") || lower.Contains("example") ||
                lower.Contains("placeholder") || lower.Contains("dummy")) return false;
            foreach (string placeholder in Placeholders)
            {
                if (lower.Contains(placeholder)) return false;
            }
            if (trimmed.StartsWith("<") || trimmed.StartsWith("\u0024") || trimmed.StartsWith("{") || trimmed.StartsWith("[")) return false;
            if (trimmed.EndsWith("_") || trimmed.EndsWith("-")) return false;
            int classes = 0;
            if (trimmed.Any(char.IsLower)) classes++;
            if (trimmed.Any(char.IsUpper)) classes++;
            if (trimmed.Any(char.IsDigit)) classes++;
            if (trimmed.Any(delegate(char c) { return !char.IsLetterOrDigit(c); })) classes++;
            if (classes < 2) return false;
            if (trimmed.All(delegate(char c) { return c == 'a' || c == 'A'; })) return false;
            return true;
        }

        private static string InferProvider(string name, string path)
        {
            string text = (name + " " + path).ToLowerInvariant();
            if (text.Contains("openai")) return "OpenAI";
            if (text.Contains("anthropic") || text.Contains("claude")) return "Anthropic";
            if (text.Contains("deepseek")) return "DeepSeek";
            if (text.Contains("gemini") || text.Contains("google") || text.Contains("googles") || text.Contains("googlesearch")) return "Google AI";
            if (text.Contains("azure")) return "Azure AI";
            if (text.Contains("dashscope") || text.Contains("aliyun") || text.Contains("qwen")) return "通义千问";
            if (text.Contains("moonshot") || text.Contains("kimi")) return "Moonshot";
            if (text.Contains("minimax")) return "MiniMax";
            if (text.Contains("baidu") || text.Contains("ernie")) return "百度智能云";
            if (text.Contains("siliconflow")) return "SiliconFlow";
            if (text.Contains("openrouter")) return "OpenRouter";
            if (text.Contains("together")) return "Together AI";
            if (text.Contains("groq")) return "Groq";
            if (text.Contains("mistral")) return "Mistral";
            if (text.Contains("cohere")) return "Cohere";
            if (text.Contains("voyage")) return "Voyage AI";
            if (text.Contains("elevenlabs")) return "ElevenLabs";
            if (text.Contains("stability")) return "Stability AI";
            if (text.Contains("replicate")) return "Replicate";
            if (text.Contains("hugging") || text.Contains("hf_") || text.Contains("hf-")) return "Hugging Face";
            if (text.Contains("github")) return "GitHub";
            if (text.Contains("perplexity")) return "Perplexity";
            if (text.Contains("xai") || text.Contains("x_ai")) return "xAI";
            if (text.Contains("serper")) return "Serper";
            if (text.Contains("tavily")) return "Tavily";
            if (text.Contains("exa")) return "Exa";
            if (text.Contains("fal_") || text.Contains(" fal ")) return "Fal";
            if (text.Contains("cloudflare")) return "Cloudflare";
            if (text.Contains("vercel")) return "Vercel";
            if (text.Contains("notion")) return "Notion";
            if (text.Contains("slack")) return "Slack";
            if (text.Contains("supabase")) return "Supabase";
            return "其他";
        }

        private static string CompactPath(string path)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!String.IsNullOrEmpty(home) && path.StartsWith(home, StringComparison.OrdinalIgnoreCase))
                return "%USERPROFILE%" + path.Substring(home.Length);
            return path;
        }
    }
}
