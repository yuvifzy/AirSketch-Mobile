using System.Collections.Generic;
using AirSketch.App;
using NUnit.Framework;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class HapticsServiceTests
    {
        [TestCase(50, 1, false)]
        [TestCase(100, 2, true)]
        public void Trigger_EnforcesEightyMillisecondRateLimit(
            long secondEventTime, int expectedCalls, bool expectSecondCall)
        {
            long now = 0;
            var calls = new List<VibrationCall>();
            var service = new HapticsService(
                () => now,
                (duration, amplitude) => calls.Add(new VibrationCall(duration, amplitude)));

            service.Trigger(HapticEvent.Draw);
            now = secondEventTime;
            service.Trigger(HapticEvent.Launch);

            Assert.That(calls.Count, Is.EqualTo(expectedCalls));
            if (expectSecondCall)
            {
                Assert.That(calls[1].Duration, Is.EqualTo(15));
                Assert.That(calls[1].Amplitude, Is.EqualTo(90));
            }
        }

        [TestCase(HapticEvent.Draw, 10, 48)]
        [TestCase(HapticEvent.Launch, 15, 90)]
        [TestCase(HapticEvent.NearMiss, 40, 145)]
        [TestCase(HapticEvent.Collision, 200, 255)]
        [TestCase(HapticEvent.Success, 60, 190)]
        [TestCase(HapticEvent.Fail, 200, 230)]
        public void Trigger_MapsEachEventToItsPattern(
            HapticEvent hapticEvent, int expectedDuration, int expectedAmplitude)
        {
            var calls = new List<VibrationCall>();
            var service = new HapticsService(
                () => 0,
                (duration, amplitude) => calls.Add(new VibrationCall(duration, amplitude)));

            service.Trigger(hapticEvent);

            Assert.That(calls, Has.Count.EqualTo(1));
            Assert.That(calls[0].Duration, Is.EqualTo(expectedDuration));
            Assert.That(calls[0].Amplitude, Is.EqualTo(expectedAmplitude));
        }

        [Test]
        public void Trigger_WhenDisabled_DoesNotVibrate()
        {
            var calls = new List<VibrationCall>();
            var service = new HapticsService(
                () => 0,
                (duration, amplitude) => calls.Add(new VibrationCall(duration, amplitude)))
            {
                Enabled = false
            };

            service.Trigger(HapticEvent.Draw);

            Assert.That(calls, Is.Empty);
        }

        [Test]
        public void Trigger_AtZeroIntensity_DoesNotVibrate()
        {
            var calls = new List<VibrationCall>();
            var service = new HapticsService(
                () => 0,
                (duration, amplitude) => calls.Add(new VibrationCall(duration, amplitude)))
            {
                Intensity = 0f
            };

            service.Trigger(HapticEvent.Draw);

            Assert.That(calls, Is.Empty);
        }

        private readonly struct VibrationCall
        {
            public readonly int Duration;
            public readonly int Amplitude;

            public VibrationCall(int duration, int amplitude)
            {
                Duration = duration;
                Amplitude = amplitude;
            }
        }
    }
}
