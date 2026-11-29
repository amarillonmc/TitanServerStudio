using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace TitanServerStudio
{
    internal static class LiveGates
    {
        // Match GameMonsterAllAdd's EventMobs inputs. Option Reload reads its
        // own INI switches before opening its dependent tables.
        static readonly Dictionary<string,int> monsters = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase) {
            {"SCFData/EventMobs/SCF_RaklionEvent.dat",1},{"SCFData/EventMobs/SCF_ImperialGuardian.dat",2},
            {"SCFData/EventMobs/SCF_BlueEvent.dat",3},{"SCFData/EventMobs/SCF_SummerEvent.dat",4},
            {"SCFData/EventMobs/SCF_XMasEvent.dat",5},{"SCFData/EventMobs/SCF_SkyEvent.dat",6},
            {"SCFData/EventMobs/SCF_BossAttack.dat",7},{"SCFData/EventMobs/SCF_SwampEvent.dat",8}
        };
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint message,UIntPtr wParam,IntPtr lParam,
            uint flags,uint milliseconds,out UIntPtr result);
        static readonly uint message=RegisterWindowMessage("TitanServerStudio.GameServer.EventGate.v1");

        internal static bool? Enabled(IntPtr hwnd,string id)
        {
            int gate;
            if(hwnd==IntPtr.Zero || id==null || !monsters.TryGetValue(id.Replace('\\','/'),out gate))return null;
            UIntPtr value;
            return message!=0 && SendMessageTimeout(hwnd,message,(UIntPtr)(uint)gate,IntPtr.Zero,3,750,out value)!=IntPtr.Zero
                && value.ToUInt64()==2;
        }
    }
}
