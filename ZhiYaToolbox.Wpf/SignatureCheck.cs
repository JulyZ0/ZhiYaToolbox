using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ZhiYaToolbox;

/// <summary>
/// 数字签名校验。使用 WinVerifyTrust，可正确识别**目录签名**（Windows 系统文件
/// 大多不是内嵌签名，用 X509Certificate.CreateFromSignedFile 会误判为"无签名"）。
/// </summary>
public static class SignatureCheck
{
    private static readonly Guid WINTRUST_ACTION_GENERIC_VERIFY_V2 =
        new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    private const uint WTD_UI_NONE = 2;
    private const uint WTD_REVOKE_NONE = 0;
    private const uint WTD_CHOICE_FILE = 1;
    private const uint WTD_STATEACTION_VERIFY = 1;
    private const uint WTD_STATEACTION_CLOSE = 2;
    private const uint WTD_SAFER_FLAG = 0x00000100;
    private const uint WTD_CACHE_ONLY_URL_RETRIEVAL = 0x00001000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
    }

    [DllImport("wintrust.dll", PreserveSig = true, SetLastError = false)]
    private static extern uint WinVerifyTrust(IntPtr hwnd,
        [MarshalAs(UnmanagedType.LPStruct)] Guid actionId, IntPtr data);

    /// <summary>返回是否通过签名校验（含目录签名）。</summary>
    public static bool IsTrusted(string path, out string publisher)
    {
        publisher = "";
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

        IntPtr filePathPtr = Marshal.StringToHGlobalUni(path);
        IntPtr fileInfoPtr = IntPtr.Zero;
        IntPtr trustDataPtr = IntPtr.Zero;

        try
        {
            var fileInfo = new WINTRUST_FILE_INFO
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
                pcwszFilePath = filePathPtr
            };
            fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);

            var data = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                dwUIChoice = WTD_UI_NONE,
                fdwRevocationChecks = WTD_REVOKE_NONE,
                dwUnionChoice = WTD_CHOICE_FILE,
                pFile = fileInfoPtr,
                dwStateAction = WTD_STATEACTION_VERIFY,
                dwProvFlags = WTD_SAFER_FLAG
            };
            trustDataPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_DATA>());
            Marshal.StructureToPtr(data, trustDataPtr, false);

            uint status = WinVerifyTrust(IntPtr.Zero, WINTRUST_ACTION_GENERIC_VERIFY_V2,
                                         trustDataPtr);

            // 关闭状态，释放资源
            var close = Marshal.PtrToStructure<WINTRUST_DATA>(trustDataPtr);
            close.dwStateAction = WTD_STATEACTION_CLOSE;
            Marshal.StructureToPtr(close, trustDataPtr, false);
            WinVerifyTrust(IntPtr.Zero, WINTRUST_ACTION_GENERIC_VERIFY_V2, trustDataPtr);

            bool ok = status == 0;
            publisher = ok ? ReadPublisher(path) : ReadCompany(path);
            return ok;
        }
        catch
        {
            publisher = ReadCompany(path);
            return false;
        }
        finally
        {
            if (trustDataPtr != IntPtr.Zero) Marshal.FreeHGlobal(trustDataPtr);
            if (fileInfoPtr != IntPtr.Zero) Marshal.FreeHGlobal(fileInfoPtr);
            Marshal.FreeHGlobal(filePathPtr);
        }
    }

    private static string ReadPublisher(string path)
    {
        try
        {
            using var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(
                System.Security.Cryptography.X509Certificates.X509Certificate
                    .CreateFromSignedFile(path));
            var simple = cert.GetNameInfo(
                System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
            if (!string.IsNullOrWhiteSpace(simple)) return simple;

            var o = cert.Subject;
            int i = o.IndexOf("O=", StringComparison.Ordinal);
            return i >= 0 ? o[(i + 2)..].Split(',')[0].Trim('"') : o;
        }
        catch
        {
            var c = ReadCompany(path);
            return string.IsNullOrEmpty(c) ? "系统/目录签名" : c;
        }
    }

    private static string ReadCompany(string path)
    {
        try
        {
            var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            return vi.CompanyName ?? "";
        }
        catch { return ""; }
    }
}
