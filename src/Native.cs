using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Twigline
{
    static class Native
    {
        /// <summary>Where Recycle puts the files.</summary>
        public const string Bin = "Recycle Bin";

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Makes the title bar dark or bright, as the theme is.</summary>
        public static void ColorTitleBar(Window w)
        {
            int dark = AppTheme.Light ? 0 : 1;
            DwmSetWindowAttribute(new WindowInteropHelper(w).EnsureHandle(), 20, ref dark, 4);
        }

        /// <summary>Opens a web page in the browser. Returns false if that is not possible.</summary>
        public static Func<string, bool> OpenLink = address =>
        {
            try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { return false; }
            return true;
        };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp
        {
            public IntPtr Hwnd;
            public uint Func;
            public string From, To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
            public IntPtr Mappings;
            public string Title;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref FileOp op);

        /// <summary>Moves files to the Recycle Bin.</summary>
        public static void Recycle(ICollection<string> files)
        {
            if (files.Count == 0) return;
            var op = new FileOp { Func = 3, From = string.Join("\0", files) + "\0\0", Flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 };
            int r = SHFileOperation(ref op);
            if (r != 0 || op.Aborted)
                throw new GitException("Some files could not be moved to the Recycle Bin (code " + r + "). They may be open in another program. Files that were already moved can be restored from the Recycle Bin.");
        }

        /// <summary>The modern Windows folder picker. Returns null if canceled.</summary>
        public static string PickFolder(Window owner, string title)
        {
            var dlg = (IFileOpenDialog)new FileOpenDialogClass();
            try
            {
                dlg.SetOptions(0x20 | 0x40);
                dlg.SetTitle(title);
                if (dlg.Show(new WindowInteropHelper(owner).Handle) != 0) return null;
                IShellItem item;
                dlg.GetResult(out item);
                string path;
                item.GetDisplayName(0x80058000, out path);
                return path;
            }
            finally { Marshal.ReleaseComObject(dlg); }
        }

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FileOpenDialogClass { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr specs);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }
}
