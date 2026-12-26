using System;
using System.IO;

namespace Keymorra
{
    public static class RuntimePaths
    {
        public static string AppDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keymorra"); }
        }

        public static string DefaultDataDirectory
        {
            get { return Path.Combine(AppDirectory, "data"); }
        }
    }
}
