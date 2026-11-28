using System;
using System.Diagnostics;

namespace OrbisAI.UI
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try
            {
                var application = new OrbisAIApplication();
                application.RunApplication();
            }
            catch (Exception error)
            {
                Debugger.Log(0, "OrbisAI", error.ToString() + Environment.NewLine);
                throw;
            }
        }
    }
}
