using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System;
using System.IO;
using System.Threading.Tasks;

namespace ICE.Sounds
{
    public static class SoundPlayer
    {
        public static Task InitializeAsync() => Task.CompletedTask;

        public static async Task PlaySoundAsync()
        {
            try
            {
                var tone = new SignalGenerator { Frequency = 880, Gain = C.SoundVolume * 0.2, Type = SignalGeneratorType.Sin };
                var volumeProvider = tone.Take(TimeSpan.FromMilliseconds(180));

                var waveOut = new WasapiOut(AudioClientShareMode.Shared, latency: 200);
                var tcs = new TaskCompletionSource<bool>();

                waveOut.PlaybackStopped += (_, _) =>
                {
                    tcs.TrySetResult(true);
                    waveOut.Dispose();
                };

                waveOut.Init(volumeProvider);
                waveOut.Play();

                await tcs.Task.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                PluginLog.Error($"Failed to play sound: {ex}");
            }
        }
    }
}
