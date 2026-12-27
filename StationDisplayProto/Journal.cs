using System;
using System.IO;
using System.Text;
using Colossal.Logging;
using Colossal.PSI.Environment;

namespace StationDisplayProto
{
    /// <summary>
    /// The log of the mod: every line goes to Logs/StationMaker.log and to a copy in ModsData/StationMaker/Logs. The game empties its Logs folder
    /// when it starts, so after a crash what the session wrote is gone from there; the copies keep this session and the two before it for BugReport.
    /// </summary>
    public sealed class Journal
    {
        public const int Sessions = 3;

        private readonly ILog m_Log;
        private readonly object m_Lock = new object();
        private StreamWriter m_Copy;
        private bool m_Failed;

        public Journal(ILog log) => m_Log = log;

        public static string DataFolder => Path.Combine(EnvPath.kUserDataPath, "ModsData", "StationMaker");

        /// <summary>The copy of this session (0) or of those before it.</summary>
        public static string Of(int age) => Path.Combine(DataFolder, "Logs", age == 0 ? "session.log" : "session-" + age + ".log");

        public void Info(string text) { m_Log.Info(text); Copy("INFO", text); }
        public void Warn(string text) { m_Log.Warn(text); Copy("WARN", text); }
        public void Warn(Exception e, string text) { m_Log.Warn(e, text); Copy("WARN", text + "\n" + e); }
        public void Error(string text) { m_Log.Error(text); Copy("ERROR", text); }
        public void Error(Exception e, string text) { m_Log.Error(e, text); Copy("ERROR", text + "\n" + e); }

        private void Copy(string level, string text)
        {
            lock (m_Lock)
            {
                if (m_Failed) return;
                try
                {
                    if (m_Copy == null) Open();
                    m_Copy.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss,fff}] [{level}]  {text}");
                }
                catch (Exception e)
                {
                    m_Failed = true;        // the log of the game still has everything
                    m_Log.Warn(e, "The copy of this log could not be written; a problem report will be without it");
                }
            }
        }

        private void Open()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Of(0)));
            for (int age = Sessions - 1; age >= 1; age--)
            {
                if (!File.Exists(Of(age - 1))) continue;
                File.Delete(Of(age));
                File.Move(Of(age - 1), Of(age));
            }
            // written line by line, so that what came before a crash is there
            m_Copy = new StreamWriter(new FileStream(Of(0), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false)) { AutoFlush = true };
        }
    }
}
