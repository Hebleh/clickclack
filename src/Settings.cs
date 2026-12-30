using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace ClickClack
{
    /// <summary>Every public field is one "Name=value" line in %APPDATA%\ClickClack\settings.ini.</summary>
    sealed class Settings
    {
        public int Hours = 0, Minutes = 0, Seconds = 0, Milliseconds = 100;
        public bool UseOffset = false;
        public int Offset = 40;
        public bool Keyboard = false;
        public Keys Key = Keys.Space;
        public int Button = 0, ClickType = 0;
        public bool RepeatForever = true;
        public int Times = 1;
        public bool FixedPosition = false;
        public int X = 0, Y = 0;
        public Keys Hotkey = Keys.F6;

        static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClickClack", "settings.ini"); }
        }

        public static Settings Load()
        {
            var s = new Settings();
            string[] lines;
            try { lines = File.ReadAllLines(FilePath); }
            catch (IOException) { return s; }
            catch (UnauthorizedAccessException) { return s; }

            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                FieldInfo field = typeof(Settings).GetField(line.Substring(0, eq));
                if (field == null) continue;
                string value = line.Substring(eq + 1);
                int number;
                bool flag;
                if (field.FieldType == typeof(bool)) { if (bool.TryParse(value, out flag)) field.SetValue(s, flag); }
                else if (int.TryParse(value, out number))
                    field.SetValue(s, field.FieldType == typeof(Keys) ? (object)(Keys)number : number);
            }
            return s;
        }

        public void Save()
        {
            var text = new StringBuilder();
            foreach (FieldInfo field in typeof(Settings).GetFields())
            {
                object value = field.GetValue(this);
                text.AppendLine(field.Name + "=" + (value is Keys ? (int)(Keys)value : value));
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, text.ToString());
            }
            catch (IOException) { }               // not worth blocking the exit for
            catch (UnauthorizedAccessException) { }
        }
    }
}
