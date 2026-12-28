using System;
using MicSpeakerTester.UI;
using WUH.Shared;

namespace MicSpeakerTester
{
    internal static class Program
    {
        [STAThread]
        private static void Main() => UtilityForm.RunApp("Mic & Speaker Tester", () => new MainForm());
    }
}
