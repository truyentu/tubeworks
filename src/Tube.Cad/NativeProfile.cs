using System;
using System.Runtime.InteropServices;

namespace Tube.Cad
{
    public static class NativeProfile
    {
        [DllImport("TKDESTEP.dll", EntryPoint = "?Init@STEPControl_Controller@@SA_NXZ", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] private static extern bool InitStep();
        [DllImport("TKXSBase.dll", EntryPoint = "?SetCVal@Interface_Static@@SA_NQEBD0@Z", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] private static extern bool SetValue([MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
        [DllImport("TKXSBase.dll", EntryPoint = "?CVal@Interface_Static@@SAPEBDQEBD@Z", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr GetValue([MarshalAs(UnmanagedType.LPUTF8Str)] string key);
        [DllImport("TKXSBase.dll", EntryPoint = "?SetIVal@Interface_Static@@SA_NQEBDH@Z", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)] private static extern bool SetInteger([MarshalAs(UnmanagedType.LPUTF8Str)] string key, int value);
        [DllImport("TKXSBase.dll", EntryPoint = "?IVal@Interface_Static@@SAHQEBD@Z", CallingConvention = CallingConvention.Cdecl)]
        private static extern int GetInteger([MarshalAs(UnmanagedType.LPUTF8Str)] string key);

        // All callers must hold CadSession's process-wide lock: Interface_Static is global.
        public static void Configure(string schema = "AP203", string outputUnit = "MM")
        {
            if (!InitStep()) throw new CadException("StepProfileFailure", "STEP controller initialization failed.");
            SetChecked("xstep.cascade.unit", "MM");
            SetChecked("write.step.schema", schema);
            SetChecked("write.step.unit", outputUnit);
            if (!SetInteger("write.precision.mode", 1) || GetInteger("write.precision.mode") != 1)
                throw new CadException("StepProfileFailure", "Cannot select greatest entity tolerance for STEP uncertainty.");
            SetAssemblyMode(false);
        }
        public static void SetAssemblyMode(bool enabled)
        {
            var expected = enabled ? 1 : 0;
            if (!SetInteger("write.step.assembly", expected) || GetInteger("write.step.assembly") != expected) throw new CadException("StepProfileFailure", "Cannot set STEP assembly mode.");
        }
        private static void SetChecked(string name, string value)
        {
            if (!SetValue(name, value) || !string.Equals(Marshal.PtrToStringUTF8(GetValue(name)), value, StringComparison.OrdinalIgnoreCase))
                throw new CadException("StepProfileFailure", "OCCT rejected STEP parameter " + name + "=" + value);
        }
    }
}
