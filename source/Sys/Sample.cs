using System;
using System.Collections.Generic;

namespace MicSpeakerTester.Sys
{
    /// <summary>Made-up device names used when WUH_SAMPLE is set (screenshots).</summary>
    public static class Sample
    {
        public static Tuple<List<AudioDevice>, List<AudioDevice>> Devices() => Tuple.Create(
            new List<AudioDevice> { new AudioDevice { Id = 0, Name = "Speakers (Example Audio)" }, new AudioDevice { Id = 1, Name = "Headphones (Example USB)" } },
            new List<AudioDevice> { new AudioDevice { Id = 0, Name = "Microphone (Example Audio)" } });
    }
}
