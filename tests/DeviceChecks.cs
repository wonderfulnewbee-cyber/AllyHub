using System;
using System.Runtime.InteropServices;

namespace AllyHub
{
    internal static class DeviceChecks
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Device checks: " + message);
        }

        public static void Run()
        {
            Check(Marshal.SizeOf(typeof(PadState)) == 16, "XINPUT_STATE layout");
            long time = 0;
            int count = 0;
            var samples = new PadState?[4];
            var pad = new PadReader(delegate(int slot) { count++; return samples[slot]; }, () => time);

            samples[2] = new PadState { Buttons = 0x1000 };
            Check(pad.Poll(false) == null && count == 0, "no polling while inactive");
            Check(pad.Poll(true) == null, "held A on initial connect");
            samples[2] = new PadState();
            Check(pad.Poll(true) == null, "arm after release");
            samples[2] = new PadState { Buttons = 0x1000 };
            Check(pad.Poll(true) == PadAction.Accept, "A edge");
            time += 500;
            Check(pad.Poll(true) == null, "A cannot repeat");
            pad.Poll(false);
            Check(pad.Poll(true) == null, "held A on return to foreground");
            samples[2] = new PadState { LeftX = 3000 };
            Check(pad.Poll(true) == null, "drift counts as neutral");
            samples[2] = new PadState { LeftX = short.MinValue, LeftY = 26000 };
            Check(pad.Poll(true) == PadAction.Left, "dominant axis and signed minimum");
            time += 80;
            Check(pad.Poll(true) == null, "initial delay");
            time += 450;
            Check(pad.Poll(true) == PadAction.Left, "held direction repeats");
            samples[2] = new PadState { Buttons = 0x1000, LeftX = -30000 };
            Check(pad.Poll(true) == PadAction.Accept, "button edge wins over held direction");
            time += 4000;
            Check(pad.Poll(true) == null, "resume suppresses stale input");
            samples[2] = null;
            samples[0] = new PadState { Buttons = 0x0010 };
            Check(pad.Poll(true) == null, "new controller waits for release");
            time += 2000;
            Check(pad.Poll(true) == null, "held button on new controller");
            samples[0] = new PadState();
            pad.Poll(true);
            var buttons = new ushort[] { 1, 2, 4, 8, 0x100, 0x200, 0x2000, 0x10 };
            var actions = new[] { PadAction.Up, PadAction.Down, PadAction.Left, PadAction.Right,
                PadAction.PreviousTab, PadAction.NextTab, PadAction.Back, PadAction.Menu };
            for (int i = 0; i < actions.Length; i++)
            {
                samples[0] = new PadState { Buttons = buttons[i] };
                Check(pad.Poll(true) == actions[i], "button " + actions[i]);
                samples[0] = new PadState();
                pad.Poll(true);
            }

            Check(Device.Battery(1, 8, 42).Value.Charging && Device.Battery(1, 8, 42).Value.Percent == 42, "charging battery");
            Check(!Device.Battery(1, 1, 100).Value.Charging, "plugged in but not charging");
            Check(!Device.Battery(0, 1, 80).Value.Charging && Device.Battery(0, 1, 80).Value.Percent == 80, "discharging battery");
            Check(!Device.Battery(255, 255, 255).HasValue, "unknown battery");
            Check(!Device.Battery(0, 128, 30).HasValue, "no battery");
        }
    }
}
