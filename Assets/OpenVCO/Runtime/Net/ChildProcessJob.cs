using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace OpenVCO.Net
{
    /// <summary>
    /// Ties the local server's lifetime to this client on Windows: the child process goes into a job object with
    /// KILL_ON_JOB_CLOSE, so when the client ends in any way (crash, task kill, Alt+F4 before OnApplicationQuit) the job
    /// handle closes and Windows ends the server too. Without it an orphaned server kept the character in memory and
    /// later wrote its stale copy over data/accounts.json, which the next server shares (QA: progress lost on relog).
    /// </summary>
    public static class ChildProcessJob
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        static IntPtr _job;

        public static void Adopt(int processId)
        {
            try
            {
                if (_job == IntPtr.Zero)
                {
                    _job = CreateJobObject(IntPtr.Zero, null);
                    if (_job == IntPtr.Zero) return;
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                    int size = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                    IntPtr ptr = Marshal.AllocHGlobal(size);
                    try
                    {
                        Marshal.StructureToPtr(info, ptr, false);
                        if (!SetInformationJobObject(_job, JobObjectExtendedLimitInformation, ptr, (uint)size)) { Warn("SetInformationJobObject"); return; }
                    }
                    finally { Marshal.FreeHGlobal(ptr); }
                }
                IntPtr process = OpenProcess(PROCESS_SET_QUOTA | PROCESS_TERMINATE, false, processId);
                if (process == IntPtr.Zero) { Warn("OpenProcess"); return; }
                try { if (!AssignProcessToJobObject(_job, process)) Warn("AssignProcessToJobObject"); }
                finally { CloseHandle(process); }
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] server job object: " + e.Message); }
        }

        static void Warn(string call) => Debug.LogWarning("[OpenVCO] server job object: " + call + " failed (" + Marshal.GetLastWin32Error() + ")");

        const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        const int JobObjectExtendedLimitInformation = 9;
        const uint PROCESS_SET_QUOTA = 0x0100, PROCESS_TERMINATE = 0x0001;

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int processId);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr handle);
#else
        public static void Adopt(int processId) { }
#endif
    }
}
