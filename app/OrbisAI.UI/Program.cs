using System;
using System.Diagnostics;
using OrbisAI.UI;

namespace Orbis
{
    // PS4-OpenOrbis-Mono invokes this exact managed entry point.
    public static class Program
    {
        public static void Main(string[] args)
        {
            try
            {
                using (var application = new OrbisAIApplication())
                {
                    application.RunApplication();
                }
            }
            catch (Exception error)
            {
                Debugger.Log(0, "OrbisAI", error.ToString() + Environment.NewLine);
                throw;
            }
        }
    }
}