using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EdgePad
{
    public sealed class BatteryInfo
    {
        public int Percent;       // 0..100
        public bool Charging;     // 仅当设备明确上报充电标志时为 true
        public string Source;     // "Bluetooth" / "HID" / "Apple"
    }

    /// <summary>
    /// 无线触摸板电量检测（纯 Win32 PnP + HID，零外部依赖）：
    /// 1) 蓝牙 / BLE 无线触摸板：通过当前 PTP 触摸板 HID 接口反查 ContainerId，
    ///    在同一物理设备容器下读取 Windows 蓝牙电量属性 DEVPKEY_Bluetooth_Battery，
    ///    不会误读到其他蓝牙鼠标、键盘或耳机的电量。
    /// 2) USB / 2.4G / 蓝牙 HID 电池集合：遍历同容器（或同 VID/PID）的 HID 集合，
    ///    读取标准 HID Battery Strength (0x0006/0x0020 或 0x0085/0x0066) 或 Apple Magic Trackpad 0x90 报告。
    /// </summary>
    public static class TouchpadBattery
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        private static readonly DEVPROPKEY PKEY_Device_InstanceId =
            new DEVPROPKEY { fmtid = new Guid("78C34FC8-104A-4ACA-9EA4-524D52996E57"), pid = 256 };

        private static readonly DEVPROPKEY PKEY_Device_ContainerId =
            new DEVPROPKEY { fmtid = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), pid = 2 };

        private static readonly DEVPROPKEY PKEY_Bluetooth_Battery =
            new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };

        private static readonly Guid BaseSystemContainer = new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

        private const int CR_SUCCESS = 0;
        private const int DIGCF_PRESENT = 0x02;
        private const int DIGCF_ALLCLASSES = 0x04;

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_Interface_PropertyW(
            string pszDeviceInterface, ref DEVPROPKEY propertyKey, out uint propertyType,
            byte[] propertyBuffer, ref uint propertyBufferSize, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_DevNode_PropertyW(
            uint dnDevInst, ref DEVPROPKEY propertyKey, out uint propertyType,
            byte[] propertyBuffer, ref uint propertyBufferSize, uint ulFlags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, int memberIndex, ref SP_DEVINFO_DATA deviceInfoData);

        /// <summary>查询给定触摸板 HID 路径对应的无线电量；有线或不支持上报时返回 false。</summary>
        public static bool TryQuery(IEnumerable<string> touchpadHidPaths, out BatteryInfo info)
        {
            info = null;
            if (touchpadHidPaths == null) return false;

            var containers = new HashSet<Guid>();
            var vidPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var path in touchpadHidPaths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                Guid cid;
                if (TryGetContainerIdFromInterface(path, out cid) && cid != Guid.Empty && cid != BaseSystemContainer)
                    containers.Add(cid);

                string vp = ExtractVidPid(path);
                if (!string.IsNullOrEmpty(vp)) vidPids.Add(vp);
            }

            // 1) 优先查同物理容器下的蓝牙 / BLE 电量（DEVPKEY_Bluetooth_Battery）
            if (containers.Count > 0 && TryQueryBluetoothBattery(containers, out info))
                return true;

            // 2) 回退：查同物理容器（或同 VID/PID）的 HID 电池特征报告
            if (TryQueryHidBattery(containers, vidPids, out info))
                return true;

            return false;
        }

        /// <summary>按单个 PnP InstanceId 查其所在容器的蓝牙电量（主要用于自检验证 PnP 链路）。</summary>
        public static bool TryQueryByInstanceId(string instanceId, out BatteryInfo info)
        {
            info = null;
            if (string.IsNullOrEmpty(instanceId)) return false;
            uint devInst;
            if (CM_Locate_DevNodeW(out devInst, instanceId, 0) != CR_SUCCESS) return false;
            Guid cid;
            if (!TryGetDevNodeGuid(devInst, PKEY_Device_ContainerId, out cid) || cid == Guid.Empty || cid == BaseSystemContainer)
                return false;
            return TryQueryBluetoothBattery(new HashSet<Guid> { cid }, out info);
        }

        private static bool TryGetContainerIdFromInterface(string hidPath, out Guid containerId)
        {
            containerId = Guid.Empty;
            var key = PKEY_Device_InstanceId;
            uint ptype, size = 512;
            byte[] buf = new byte[size];
            if (CM_Get_Device_Interface_PropertyW(hidPath, ref key, out ptype, buf, ref size, 0) != CR_SUCCESS || size < 4)
                return false;

            string instanceId = Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
            if (string.IsNullOrEmpty(instanceId)) return false;

            uint devInst;
            if (CM_Locate_DevNodeW(out devInst, instanceId, 0) != CR_SUCCESS)
                return false;

            return TryGetDevNodeGuid(devInst, PKEY_Device_ContainerId, out containerId);
        }

        private static bool TryGetDevNodeGuid(uint devInst, DEVPROPKEY key, out Guid guid)
        {
            guid = Guid.Empty;
            uint ptype, size = 16;
            byte[] buf = new byte[16];
            if (CM_Get_DevNode_PropertyW(devInst, ref key, out ptype, buf, ref size, 0) != CR_SUCCESS || size != 16)
                return false;
            guid = new Guid(buf);
            return true;
        }

        private static bool TryQueryBluetoothBattery(HashSet<Guid> targetContainers, out BatteryInfo info)
        {
            info = null;
            IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
            if (set == new IntPtr(-1) || set == IntPtr.Zero) return false;

            try
            {
                var did = new SP_DEVINFO_DATA();
                did.cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
                byte[] batBuf = new byte[8];

                for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref did); i++)
                {
                    Guid cid;
                    if (!TryGetDevNodeGuid(did.DevInst, PKEY_Device_ContainerId, out cid)) continue;
                    if (!targetContainers.Contains(cid)) continue;

                    var batKey = PKEY_Bluetooth_Battery;
                    uint ptype, bsz = (uint)batBuf.Length;
                    if (CM_Get_DevNode_PropertyW(did.DevInst, ref batKey, out ptype, batBuf, ref bsz, 0) != CR_SUCCESS || bsz < 1)
                        continue;

                    int pct = bsz >= 4 ? (int)BitConverter.ToUInt32(batBuf, 0) : batBuf[0];
                    if (pct >= 0 && pct <= 100)
                    {
                        info = new BatteryInfo { Percent = pct, Charging = false, Source = "Bluetooth" };
                        return true;
                    }
                }
            }
            catch { }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return false;
        }

        private static bool TryQueryHidBattery(HashSet<Guid> targetContainers, HashSet<string> targetVidPids, out BatteryInfo info)
        {
            info = null;
            if (targetContainers.Count == 0 && targetVidPids.Count == 0) return false;

            foreach (var path in Native.EnumHidPaths())
            {
                bool matched = false;
                if (targetContainers.Count > 0)
                {
                    Guid cid;
                    if (TryGetContainerIdFromInterface(path, out cid) && targetContainers.Contains(cid))
                        matched = true;
                }
                if (!matched && targetVidPids.Count > 0)
                {
                    string vp = ExtractVidPid(path);
                    if (!string.IsNullOrEmpty(vp) && targetVidPids.Contains(vp))
                        matched = true;
                }
                if (!matched) continue;

                var h = Native.CreateFileW(path, 0, 0x1 | 0x2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid) continue;

                IntPtr pp = IntPtr.Zero;
                try
                {
                    if (!Native.HidD_GetPreparsedData(h, out pp)) continue;
                    Native.HIDP_CAPS caps;
                    if (Native.HidP_GetCaps(pp, out caps) != Native.HIDP_STATUS_SUCCESS) continue;
                    if (caps.FeatureReportByteLength < 2) continue;

                    // 2a) 标准 HID 电池特征值（0x0006/0x0020 Battery Strength 或 0x0085/0x0066 RemainingCapacity）
                    if (caps.NumberFeatureValueCaps > 0)
                    {
                        ushort nf = caps.NumberFeatureValueCaps;
                        byte[] vbuf = new byte[72 * nf];
                        if (Native.HidP_GetValueCaps(2, vbuf, ref nf, pp) == Native.HIDP_STATUS_SUCCESS)
                        {
                            for (int k = 0; k < nf; k++)
                            {
                                int o = k * 72;
                                if (vbuf[o + 12] != 0) continue; // isRange
                                ushort up = BitConverter.ToUInt16(vbuf, o);
                                byte rid = vbuf[o + 2];
                                int lmin = BitConverter.ToInt32(vbuf, o + 40);
                                int lmax = BitConverter.ToInt32(vbuf, o + 44);
                                ushort usage = BitConverter.ToUInt16(vbuf, o + 56);

                                bool isBat = (up == 0x0006 && usage == 0x0020)
                                          || (up == 0x0085 && usage == 0x0066);
                                if (!isBat) continue;

                                byte[] rep = new byte[caps.FeatureReportByteLength];
                                rep[0] = rid;
                                if (!Native.HidD_GetFeature(h, rep, rep.Length)) continue;

                                uint raw;
                                if (Native.HidP_GetUsageValue(2, up, 0, usage, out raw, pp, rep, (uint)rep.Length) == Native.HIDP_STATUS_SUCCESS)
                                {
                                    int pct = (lmax > lmin)
                                        ? (int)Math.Round(((int)raw - lmin) * 100.0 / (lmax - lmin))
                                        : (int)raw;
                                    if (pct >= 0 && pct <= 100)
                                    {
                                        info = new BatteryInfo { Percent = pct, Charging = false, Source = "HID" };
                                        return true;
                                    }
                                }
                            }
                        }
                    }

                    // 2b) Apple Magic Trackpad 2/3 (VID_05AC) 专属电量 Feature Report 0x90
                    if (path.IndexOf("vid_05ac", StringComparison.OrdinalIgnoreCase) >= 0 && caps.FeatureReportByteLength >= 3)
                    {
                        byte[] rep = new byte[caps.FeatureReportByteLength];
                        rep[0] = 0x90;
                        if (Native.HidD_GetFeature(h, rep, rep.Length) && rep[0] == 0x90 && rep[1] <= 3 && rep[2] <= 100)
                        {
                            info = new BatteryInfo { Percent = rep[2], Charging = (rep[1] & 1) != 0, Source = "Apple" };
                            return true;
                        }
                    }
                }
                catch { }
                finally
                {
                    if (pp != IntPtr.Zero) Native.HidD_FreePreparsedData(pp);
                    h.Dispose();
                }
            }

            return false;
        }

        private static string ExtractVidPid(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int iv = path.IndexOf("vid_", StringComparison.OrdinalIgnoreCase);
            int ip = path.IndexOf("pid_", StringComparison.OrdinalIgnoreCase);
            if (iv < 0 || ip < 0 || iv + 8 > path.Length || ip + 8 > path.Length) return null;
            return path.Substring(iv, 8) + "&" + path.Substring(ip, 8);
        }
    }
}
