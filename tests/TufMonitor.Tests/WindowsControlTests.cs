using System;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class WindowsControlTests
    {
        private sealed class FakeControls : IWindowsControlService
        {
            public int PowerCalls;
            public PowerAction LastPower;
            public AudioState ReadAudio() => new AudioState(42, false);
            public BrightnessState ReadBrightness() => new BrightnessState(75);
            public void SetVolume(int percent) { }
            public void SetMute(bool muted) { }
            public void SetBrightness(int percent) { }
            public void SendMedia(MediaAction action) { }
            public void Launch(LocalApp application) { }
            public void RequestPower(PowerAction action) { PowerCalls++; LastPower = action; }
        }

        [Test]
        public void VolumeAcceptsZeroAndOneHundred()
        {
            Assert.Equal(0, ControlPolicy.VolumePercent(0));
            Assert.Equal(100, ControlPolicy.VolumePercent(100));
            Assert.Equal(43, ControlPolicy.VolumePercent(42.5));
        }

        [Test]
        public void VolumeRejectsInvalidValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.VolumePercent(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.VolumePercent(101));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.VolumePercent(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.VolumePercent(double.PositiveInfinity));
        }

        [Test]
        public void BrightnessEnforcesVisibleMinimum()
        {
            Assert.Equal(5, ControlPolicy.BrightnessPercent(5));
            Assert.Equal(100, ControlPolicy.BrightnessPercent(100));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.BrightnessPercent(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.BrightnessPercent(4.99));
        }

        [Test]
        public void BrightnessUsesOnlySupportedLevels()
        {
            Assert.Equal((byte)60, ControlPolicy.NearestBrightnessLevel(55, new byte[] { 0, 20, 40, 60, 100 }));
            Assert.Equal((byte)10, ControlPolicy.NearestBrightnessLevel(5, new byte[] { 0, 10, 50, 100 }));
            Assert.Equal((byte)60, ControlPolicy.NearestBrightnessLevel(50, new byte[] { 40, 60 }));
        }

        [Test]
        public void BrightnessDoesNotInventLevels()
        {
            Assert.Throws<InvalidOperationException>(() => ControlPolicy.NearestBrightnessLevel(50, null));
            Assert.Throws<InvalidOperationException>(() => ControlPolicy.NearestBrightnessLevel(50, new byte[] { 0, 1, 200 }));
        }

        [Test]
        public void UnavailableDevicesRemainUnavailable()
        {
            var audio = new AudioState(null, null, "Aucune sortie");
            var brightness = new BrightnessState(null, "Non compatible");
            Assert.False(audio.IsAvailable);
            Assert.Null(audio.Volume);
            Assert.False(brightness.IsAvailable);
            Assert.Null(brightness.Percent);
            Assert.True(new AudioState(0, true).IsAvailable);
            Assert.True(new BrightnessState(50).IsAvailable);
        }

        [Test]
        public void DangerousActionsAreNotSentWithoutConfirmation()
        {
            var fake = new FakeControls();
            foreach (var action in new[] { PowerAction.Sleep, PowerAction.Restart, PowerAction.Shutdown })
            {
                Assert.True(ControlPolicy.PowerRequiresConfirmation(action));
                Assert.False(ControlPolicy.TryRequestPower(fake, action, false));
            }
            Assert.Equal(0, fake.PowerCalls);
        }

        [Test]
        public void ConfirmedPowerActionCallsOnlyFakeService()
        {
            var fake = new FakeControls();
            Assert.True(ControlPolicy.TryRequestPower(fake, PowerAction.Restart, true));
            Assert.Equal(1, fake.PowerCalls);
            Assert.Equal(PowerAction.Restart, fake.LastPower);
        }

        [Test]
        public void LockIsExplicitButDoesNotRequireExtraConfirmation()
        {
            var fake = new FakeControls();
            Assert.False(ControlPolicy.PowerRequiresConfirmation(PowerAction.Lock));
            Assert.True(ControlPolicy.TryRequestPower(fake, PowerAction.Lock, false));
            Assert.Equal(PowerAction.Lock, fake.LastPower);
        }

        [Test]
        public void PowerCommandsDoNotForceAppsToClose()
        {
            Assert.Equal("/s /t 0", ControlPolicy.ShutdownArguments(PowerAction.Shutdown));
            Assert.Equal("/r /t 0", ControlPolicy.ShutdownArguments(PowerAction.Restart));
            Assert.DoesNotContain("/f", ControlPolicy.ShutdownArguments(PowerAction.Shutdown));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.ShutdownArguments(PowerAction.Lock));
            Assert.Throws<ArgumentOutOfRangeException>(() => ControlPolicy.PowerRequiresConfirmation((PowerAction)99));
        }
    }
}
