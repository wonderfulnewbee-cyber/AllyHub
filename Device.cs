using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AllyHub
{
    internal enum PadAction { Left, Right, Up, Down, Accept, Back, Menu, PreviousTab, NextTab }

    // XINPUT_STATE includes an XINPUT_GAMEPAD immediately after its packet number.
    [StructLayout(LayoutKind.Sequential)]
    internal struct PadState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    internal sealed class PadReader
    {
        [DllImport("xinput1_4.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint XInputGetState(uint slot, out PadState state);

        private readonly Func<int, PadState?> read;
        private readonly Func<long> now;
        private int slot = -1;
        private long nextScan, lastPoll = -1, repeatAt;
        private bool armed;
        private ushort lastButtons;
        private PadAction? lastDirection;

        public PadReader() : this(ReadNative, CurrentMilliseconds) {}

        private static long CurrentMilliseconds()
        {
            return (long)(Stopwatch.GetTimestamp() * (1000.0 / Stopwatch.Frequency));
        }

        internal PadReader(Func<int, PadState?> read, Func<long> now)
        {
            this.read = read;
            this.now = now;
        }

        private static PadState? ReadNative(int slot)
        {
            PadState state;
            return XInputGetState((uint)slot, out state) == 0 ? (PadState?)state : null;
        }

        public PadAction? Poll(bool foreground)
        {
            if (!foreground)
            {
                slot = -1;
                nextScan = 0;
                armed = false;
                return null;
            }
            long tick = now();
            if (lastPoll >= 0 && tick - lastPoll > 1000) armed = false;
            lastPoll = tick;
            PadState? sample = null;
            if (slot >= 0)
            {
                sample = read(slot);
                if (!sample.HasValue)
                {
                    slot = -1;
                    nextScan = tick;
                }
            }
            if (slot < 0)
            {
                armed = false;
                if (tick < nextScan) return null;
                nextScan = tick + 1000;
                for (int i = 0; i < 4; i++)
                {
                    sample = read(i);
                    if (sample.HasValue) { slot = i; break; }
                }
                if (!sample.HasValue) return null;
            }

            PadState state = sample.Value;
            const int commandButtons = 0x1000 | 0x2000 | 0x0010 | 0x0100 | 0x0200;
            ushort buttons = (ushort)(state.Buttons & commandButtons);
            PadAction? direction = Direction(state);
            if (!armed)
            {
                armed = buttons == 0 && !direction.HasValue;
                lastButtons = buttons;
                lastDirection = direction;
                return null;
            }

            int pressed = buttons & ~lastButtons;
            lastButtons = buttons;
            bool moved = direction != lastDirection;
            lastDirection = direction;
            if (moved) repeatAt = tick + 420;
            if ((pressed & 0x2000) != 0) return PadAction.Back;
            if ((pressed & 0x1000) != 0) return PadAction.Accept;
            if ((pressed & 0x0010) != 0) return PadAction.Menu;
            if ((pressed & 0x0100) != 0) return PadAction.PreviousTab;
            if ((pressed & 0x0200) != 0) return PadAction.NextTab;
            if (direction.HasValue && !moved && tick >= repeatAt)
            {
                repeatAt = tick + 130;
                return direction;
            }
            return moved ? direction : null;
        }

        private static PadAction? Direction(PadState state)
        {
            if ((state.Buttons & 1) != 0) return PadAction.Up;
            if ((state.Buttons & 2) != 0) return PadAction.Down;
            if ((state.Buttons & 4) != 0) return PadAction.Left;
            if ((state.Buttons & 8) != 0) return PadAction.Right;
            int x = state.LeftX, y = state.LeftY;
            if (Math.Max(Math.Abs(x), Math.Abs(y)) < 16000) return null;
            if (Math.Abs(x) >= Math.Abs(y)) return x < 0 ? PadAction.Left : PadAction.Right;
            return y < 0 ? PadAction.Down : PadAction.Up;
        }
    }

    internal static class Device
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "AllyHub";

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            public byte AcLine, Flags, Percent, SystemStatus;
            public uint Remaining, Full;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out PowerStatus status);

        internal struct BatteryReading
        {
            public int Percent;
            public bool Charging;
        }

        internal static BatteryReading? Battery(byte ac, byte flags, byte percent)
        {
            if ((flags != 255 && (flags & 128) != 0) || percent > 100) return null;
            return new BatteryReading { Percent = percent, Charging = ac != 0 && flags != 255 && (flags & 8) != 0 };
        }

        public static BatteryReading? ReadBattery()
        {
            PowerStatus status;
            return GetSystemPowerStatus(out status) ? Battery(status.AcLine, status.Flags, status.Percent) : null;
        }

        private static string StartupCommand()
        {
            return "\"" + Assembly.GetEntryAssembly().Location + "\"";
        }

        public static bool StartupEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && String.Equals(key.GetValue(RunName) as string, StartupCommand(), StringComparison.OrdinalIgnoreCase);
        }

        public static void SetStartup(bool on)
        {
            using (RegistryKey key = on ? Registry.CurrentUser.CreateSubKey(RunKey) : Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (on) key.SetValue(RunName, StartupCommand(), RegistryValueKind.String);
                else if (key != null) key.DeleteValue(RunName, false);
            }
        }


        public static void OpenGamingSettings()
        {
            try
            {
                using (Process process = Process.Start(new ProcessStartInfo("ms-settings:gaming-fullscreen") { UseShellExecute = true })) {}
            }
            catch (Win32Exception ex) { throw new InvalidOperationException("请打开 Windows 设置 → 游戏 → Xbox 模式（全屏体验）。", ex); }
        }
    }
}
