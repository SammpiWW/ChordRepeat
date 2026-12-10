using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal sealed class ChordRepeat : IDisposable
{
    private const int KeyboardHook = 13;
    private const uint Injected = 0x10;
    private const uint UnicodeKey = 4;
    private const uint KeyUp = 2;
    private const int CapsLock = 0x14;
    private const int NumLock = 0x90;
    private const int LeftShift = 0xA0;
    private const int RightShift = 0xA1;
    private const int LeftControl = 0xA2;
    private const int RightControl = 0xA3;
    private const int LeftAlt = 0xA4;
    private const int RightAlt = 0xA5;
    private const int LeftWin = 0x5B;
    private const int RightWin = 0x5C;

    private readonly HashSet<uint> down = new HashSet<uint>();
    private readonly List<Key> held = new List<Key>();
    private readonly HookProc callback;
    private readonly IntPtr hook;
    private readonly System.Windows.Forms.Timer timer;
    private IntPtr targetWindow;

    [STAThread]
    private static void Main()
    {
        bool firstInstance;
        using (var instance = new Mutex(true, @"Local\ChordRepeat", out firstInstance))
        {
            if (!firstInstance)
                return;

            try
            {
                using (var repeat = new ChordRepeat())
                    Application.Run();
            }
            catch (Win32Exception error)
            {
                MessageBox.Show(error.Message, "ChordRepeat", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private ChordRepeat()
    {
        timer = new System.Windows.Forms.Timer();
        timer.Tick += Repeat;
        callback = OnKey;
        hook = SetWindowsHookEx(KeyboardHook, callback, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
            throw new Win32Exception();
    }

    public void Dispose()
    {
        UnhookWindowsHookEx(hook);
        timer.Dispose();
    }

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code < 0)
            return CallNextHookEx(hook, code, message, data);

        var key = (Key)Marshal.PtrToStructure(data, typeof(Key));
        if ((key.Flags & Injected) == 0)
        {
            int kind = message.ToInt32();
            if (kind == 0x100 || kind == 0x104)
            {
                if (KeyDown(key))
                    return new IntPtr(1);
            }
            else if (kind == 0x101 || kind == 0x105)
            {
                down.Remove(key.VirtualKey);
                held.RemoveAll(item => item.VirtualKey == key.VirtualKey);
                if (held.Count < 2)
                    timer.Stop();
            }
        }

        return CallNextHookEx(hook, code, message, data);
    }

    private bool KeyDown(Key key)
    {
        bool initial = down.Add(key.VirtualKey);
        IntPtr window = GetForegroundWindow();
        if (targetWindow != window || IsShortcutModifier(key.VirtualKey) || ShortcutDown())
        {
            ClearChord();
            targetWindow = window;
        }

        if (window == IntPtr.Zero || IsShortcutModifier(key.VirtualKey) || ShortcutDown())
            return false;

        if (!initial)
            return held.Count >= 2 && held.Exists(item => item.VirtualKey == key.VirtualKey);

        IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(window, IntPtr.Zero));
        if (Translate(key, layout, KeyboardState()).Length == 0)
            return false;

        held.Add(key);
        if (held.Count == 2)
        {
            timer.Interval = 120;
            timer.Start();
        }
        return false;
    }

    private void ClearChord()
    {
        timer.Stop();
        held.Clear();
    }

    private void Repeat(object sender, EventArgs args)
    {
        if (GetForegroundWindow() != targetWindow || ShortcutDown())
        {
            ClearChord();
            return;
        }

        IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(targetWindow, IntPtr.Zero));
        byte[] state = KeyboardState();
        var inputs = new List<Input>();
        foreach (Key key in held)
        {
            foreach (char character in Translate(key, layout, state))
            {
                inputs.Add(Input.Text(character, UnicodeKey));
                inputs.Add(Input.Text(character, UnicodeKey | KeyUp));
            }
        }

        if (inputs.Count > 0 && GetForegroundWindow() == targetWindow)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Input)));

        timer.Interval = 75;
    }

    private static string Translate(Key key, IntPtr layout, byte[] state)
    {
        var buffer = new StringBuilder(16);
        // Flag 4 keeps the foreground application's dead-key composition intact.
        int length = ToUnicodeEx(key.VirtualKey, key.ScanCode, state, buffer, buffer.Capacity, 4, layout);
        if (length <= 0)
            return string.Empty;

        string value = buffer.ToString();
        foreach (char character in value)
        {
            if (char.IsControl(character))
                return string.Empty;
        }
        return value;
    }

    private static byte[] KeyboardState()
    {
        var state = new byte[256];
        state[CapsLock] = (byte)(GetKeyState(CapsLock) & 1);
        state[NumLock] = (byte)(GetKeyState(NumLock) & 1);
        state[LeftShift] = Pressed(LeftShift) ? (byte)0x80 : (byte)0;
        state[RightShift] = Pressed(RightShift) ? (byte)0x80 : (byte)0;
        state[0x10] = (byte)(state[LeftShift] | state[RightShift]);
        return state;
    }

    private static bool IsShortcutModifier(uint key)
    {
        return key == LeftControl || key == RightControl || key == LeftAlt ||
            key == RightAlt || key == LeftWin || key == RightWin;
    }

    private static bool ShortcutDown()
    {
        return Pressed(LeftControl) || Pressed(RightControl) || Pressed(LeftAlt) ||
            Pressed(RightAlt) || Pressed(LeftWin) || Pressed(RightWin);
    }

    private static bool Pressed(int key)
    {
        return GetAsyncKeyState(key) < 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Key
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;

        public static Input Text(char character, uint flags)
        {
            return new Input
            {
                Type = 1,
                Data = new InputData
                {
                    Keyboard = new KeyboardInput { ScanCode = character, Flags = flags }
                }
            };
        }
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int type, HookProc proc, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ToUnicodeEx(uint key, uint scanCode, byte[] state, StringBuilder buffer,
        int capacity, uint flags, IntPtr layout);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int inputSize);
}
