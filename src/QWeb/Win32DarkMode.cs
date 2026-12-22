using System;
using System.Runtime.InteropServices;

namespace QWeb
{
    /// <summary>Uses the same uxtheme preferred-app-mode entry points as Win32 dark-menu mods.</summary>
    internal static class Win32DarkMode
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetPreferredAppModeDelegate(int mode);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FlushMenuThemesDelegate();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string fileName, IntPtr file, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, IntPtr ordinal);

        static readonly IntPtr UxTheme = LoadLibraryEx("uxtheme.dll", IntPtr.Zero, 0x00000800);
        static readonly SetPreferredAppModeDelegate SetPreferredAppMode = GetDelegate<SetPreferredAppModeDelegate>(135);
        static readonly FlushMenuThemesDelegate FlushMenuThemes = GetDelegate<FlushMenuThemesDelegate>(136);

        static T GetDelegate<T>(int ordinal) where T : class
        {
            if (UxTheme == IntPtr.Zero) return null;
            IntPtr address = GetProcAddress(UxTheme, new IntPtr(ordinal));
            return address == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
        }

        public static void Apply(bool dark)
        {
            // Windhawk's ForceDark/ForceLight values are 2 and 3 respectively.
            if (SetPreferredAppMode != null) SetPreferredAppMode(dark ? 2 : 3);
            if (FlushMenuThemes != null) FlushMenuThemes();
        }
    }
}
