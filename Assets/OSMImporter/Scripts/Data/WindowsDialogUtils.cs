using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace OSMImporter.Data
{
    /// <summary>
    /// Utility class providing native Windows Explorer folder and file selection dialogs
    /// for Standalone Windows Player and Unity Editor without external plugin dependencies.
    /// </summary>
    public static class WindowsDialogUtils
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN

        // ── P/Invoke for OpenFileDialog ───────────────────────────────────────
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct OpenFileName
        {
            public int structSize;
            public IntPtr dlgOwner;
            public IntPtr instance;
            public string filter;
            public string customFilter;
            public int maxCustFilter;
            public int filterIndex;
            public string file;
            public int maxFile;
            public string fileTitle;
            public int maxFileTitle;
            public string initialDir;
            public string title;
            public int flags;
            public short fileOffset;
            public short fileExtension;
            public string defExt;
            public IntPtr custData;
            public IntPtr hook;
            public string templateName;
            public IntPtr reservedPtr;
            public int reservedInt;
            public int flagsEx;
        }

        [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool GetOpenFileName([In, Out] OpenFileName ofn);

        // ── P/Invoke for FolderBrowserDialog (SHBrowseForFolder) ───────────────
        private delegate int BrowseCallbackProc(IntPtr hwnd, int uMsg, IntPtr lParam, IntPtr lpData);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct BROWSEINFO
        {
            public IntPtr hwndOwner;
            public IntPtr pidlRoot;
            public string pszDisplayName;
            public string lpszTitle;
            public uint ulFlags;
            public BrowseCallbackProc lpfn;
            public IntPtr lParam;
            public int iImage;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHBrowseForFolder([In, Out] BROWSEINFO bi);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern bool SHGetPathFromIDList(IntPtr pidl, [Out] char[] pszPath);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pv);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        private const int OFN_FILEMUSTEXIST = 0x00001000;
        private const int OFN_PATHMUSTEXIST = 0x00000800;
        private const int OFN_NOCHANGEDIR   = 0x00000008;
        private const int OFN_EXPLORER      = 0x00080000;

        private const uint BIF_RETURNONLYFSDIRS   = 0x00000001;
        private const uint BIF_NEWDIALOGSTYLE     = 0x00000040;
        private const uint BIF_EDITBOX            = 0x00000010;

#endif

        /// <summary>
        /// Mở hộp thoại chuẩn Windows để chọn một file .osm.
        /// </summary>
        public static string OpenOsmFileDialog(string initialDir = "")
        {
            if (string.IsNullOrEmpty(initialDir) || !Directory.Exists(initialDir))
                initialDir = GetDefaultMapsFolder();

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                var ofn = new OpenFileName();
                ofn.structSize = Marshal.SizeOf(ofn);
                ofn.filter = "OpenStreetMap Files (*.osm;*.xml)\0*.osm;*.xml\0All Files (*.*)\0*.*\0";
                ofn.file = new string(new char[512]);
                ofn.maxFile = ofn.file.Length;
                ofn.fileTitle = new string(new char[256]);
                ofn.maxFileTitle = ofn.fileTitle.Length;
                ofn.initialDir = initialDir.Replace('/', '\\');
                ofn.title = "Select OpenStreetMap File";
                ofn.flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR | OFN_EXPLORER;
                ofn.dlgOwner = GetActiveWindow();

                if (GetOpenFileName(ofn))
                {
                    string path = ofn.file.TrimEnd('\0');
                    if (File.Exists(path)) return path;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WindowsDialogUtils] OpenFileDialog error: {ex.Message}");
            }
#endif
            return null;
        }

        /// <summary>
        /// Mở hộp thoại chuẩn Windows để chọn một thư mục chứa map.
        /// </summary>
        public static string OpenFolderDialog(string title = "Select Maps Folder", string initialDir = "")
        {
            if (string.IsNullOrEmpty(initialDir) || !Directory.Exists(initialDir))
                initialDir = GetDefaultMapsFolder();

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                var bi = new BROWSEINFO();
                bi.hwndOwner = GetActiveWindow();
                bi.lpszTitle = title;
                bi.ulFlags = BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE | BIF_EDITBOX;

                IntPtr pidl = SHBrowseForFolder(bi);
                if (pidl != IntPtr.Zero)
                {
                    char[] pathChars = new char[260];
                    if (SHGetPathFromIDList(pidl, pathChars))
                    {
                        string selectedPath = new string(pathChars).TrimEnd('\0').Trim();
                        CoTaskMemFree(pidl);
                        if (Directory.Exists(selectedPath))
                            return selectedPath;
                    }
                    CoTaskMemFree(pidl);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WindowsDialogUtils] FolderDialog error: {ex.Message}");
            }
#endif
            return null;
        }

        /// <summary>
        /// Quét tất cả file .osm hoặc .xml trong thư mục được chỉ định.
        /// </summary>
        public static List<string> GetOsmFilesInFolder(string folderPath)
        {
            var results = new List<string>();
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
                return results;

            try
            {
                string[] osmFiles = Directory.GetFiles(folderPath, "*.osm", SearchOption.TopDirectoryOnly);
                results.AddRange(osmFiles);

                string[] xmlFiles = Directory.GetFiles(folderPath, "*.xml", SearchOption.TopDirectoryOnly);
                foreach (var xml in xmlFiles)
                {
                    // Lọc bớt các file SUMO xml nếu có
                    string lower = Path.GetFileName(xml).ToLowerInvariant();
                    if (!lower.Contains(".net.") && !lower.Contains(".rou.") && !lower.Contains(".trips."))
                    {
                        results.Add(xml);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WindowsDialogUtils] Error scanning folder {folderPath}: {ex.Message}");
            }

            return results;
        }

        /// <summary>
        /// Tìm thư mục Maps mặc định (ưu tiên cạnh file .exe, sau đó tới SampleData hoặc StreamingAssets).
        /// </summary>
        public static string GetDefaultMapsFolder()
        {
            // 1. Thư mục Maps nằm cạnh file exe hoặc trong project
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string mapsNearExe = Path.Combine(exeDir, "Maps");
            if (Directory.Exists(mapsNearExe)) return mapsNearExe;

            // 2. Thư mục SampleData trong Assets (khi chạy trong Editor)
            string sampleInAssets = Path.Combine(Application.dataPath, "OSMImporter", "SampleData");
            if (Directory.Exists(sampleInAssets)) return sampleInAssets;

            // 3. StreamingAssets/Maps
            string streamingMaps = Path.Combine(Application.streamingAssetsPath, "Maps");
            if (Directory.Exists(streamingMaps)) return streamingMaps;

            // 4. DataPath / ../Maps
            string parentMaps = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Maps"));
            if (Directory.Exists(parentMaps)) return parentMaps;

            return exeDir;
        }
    }
}
