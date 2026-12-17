using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;

namespace BokbutRing.Clipboard
{
    /// <summary>클립보드에 있던 형식들의 바이트 사본(원문 복원용).</summary>
    internal sealed class ClipboardSnapshot
    {
        public readonly List<KeyValuePair<uint, byte[]>> Items = new List<KeyValuePair<uint, byte[]>>();
        public bool IsEmpty => Items.Count == 0;
    }

    /// <summary>
    /// Win32 클립보드 API로 직접 읽고 쓴다. OLE 클립보드(지연 렌더링·플러시)를 쓰지 않으므로
    /// 다른 프로그램이 클립보드를 읽는 순간과 겹쳐도 서로 기다리며 멈추지 않는다.
    /// 열기는 짧게 몇 번만 시도하고, 실패하면 호출한 쪽이 나중에 다시 시도한다.
    /// </summary>
    internal sealed class Win32Clipboard : IDisposable
    {
        private const uint CF_TEXT = 1, CF_BITMAP = 2, CF_METAFILEPICT = 3, CF_OEMTEXT = 7, CF_PALETTE = 9,
            CF_UNICODETEXT = 13, CF_ENHMETAFILE = 14;
        private const uint GMEM_MOVEABLE = 0x0002;
        private const long MaxSnapshotBytes = 256L * 1024 * 1024;

        private readonly HwndSource _owner;
        private readonly uint _cfHistory = RegisterClipboardFormat("CanIncludeInClipboardHistory");
        private readonly uint _cfCloud = RegisterClipboardFormat("CanUploadToCloudClipboard");

        public Win32Clipboard()
        {
            // 클립보드 소유자로 쓸 보이지 않는 메시지 전용 창(EmptyClipboard 뒤 SetClipboardData에 필요).
            var p = new HwndSourceParameters("BokbutRingClipboard") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 };
            _owner = new HwndSource(p);
        }

        public bool TryOpen(int tries)
        {
            for (int i = 0; i < tries; i++)
            {
                if (OpenClipboard(_owner.Handle)) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        /// <summary>지금 클립보드의 형식들을 복사한다. 열지 못했거나 보존할 수 있는 형식이 없으면 null.</summary>
        public ClipboardSnapshot TakeSnapshot(int tries)
        {
            if (!TryOpen(tries)) return null;
            try
            {
                var formats = new List<uint>();
                for (uint f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f)) formats.Add(f);
                bool hasUnicode = formats.Contains(CF_UNICODETEXT);
                var snap = new ClipboardSnapshot();
                long total = 0;
                foreach (uint f in formats)
                {
                    if (!IsGlobalMemoryFormat(f)) continue;
                    if (hasUnicode && (f == CF_TEXT || f == CF_OEMTEXT)) continue; // 유니코드에서 자동으로 만들어진다
                    IntPtr h = GetClipboardData(f);
                    if (h == IntPtr.Zero) continue;
                    long size = (long)GlobalSize(h).ToUInt64();
                    if (size <= 0) continue;
                    total += size;
                    if (total > MaxSnapshotBytes) return null; // 너무 큰 원문은 보존할 수 없으니 문구 붙여넣기를 취소한다
                    IntPtr p = GlobalLock(h);
                    if (p == IntPtr.Zero) continue;
                    try
                    {
                        var bytes = new byte[size];
                        Marshal.Copy(p, bytes, 0, (int)size);
                        snap.Items.Add(new KeyValuePair<uint, byte[]>(f, bytes));
                    }
                    finally { GlobalUnlock(h); }
                }
                if (snap.IsEmpty && formats.Count > 0) return null;
                return snap;
            }
            finally { CloseClipboard(); }
        }

        /// <summary>클립보드의 유니코드 글자. 없거나 열지 못하면 null.</summary>
        public string GetText(int tries)
        {
            if (!TryOpen(tries)) return null;
            try
            {
                IntPtr h = GetClipboardData(CF_UNICODETEXT);
                if (h == IntPtr.Zero) return null;
                IntPtr p = GlobalLock(h);
                if (p == IntPtr.Zero) return null;
                try { return Marshal.PtrToStringUni(p); }
                finally { GlobalUnlock(h); }
            }
            finally { CloseClipboard(); }
        }

        /// <summary>문구를 넣는다. Win+V 기록·클라우드 동기화에는 남기지 않는다.</summary>
        public bool SetText(string text, int tries)
        {
            var bytes = new byte[(text.Length + 1) * 2];
            System.Text.Encoding.Unicode.GetBytes(text, 0, text.Length, bytes, 0);
            var snap = new ClipboardSnapshot();
            snap.Items.Add(new KeyValuePair<uint, byte[]>(CF_UNICODETEXT, bytes));
            return Write(snap, tries);
        }

        /// <summary>스냅숏을 되돌린다(빈 스냅숏이면 클립보드를 비운다).</summary>
        public bool Restore(ClipboardSnapshot snap, int tries) => Write(snap, tries);

        private bool Write(ClipboardSnapshot snap, int tries)
        {
            if (!TryOpen(tries)) return false;
            try
            {
                if (!EmptyClipboard()) return false;
                foreach (var item in snap.Items) Put(item.Key, item.Value);
                if (!snap.IsEmpty)
                {
                    var zero = new byte[4];
                    if (_cfHistory != 0) Put(_cfHistory, zero);
                    if (_cfCloud != 0) Put(_cfCloud, zero);
                }
                return true;
            }
            finally { CloseClipboard(); }
        }

        private static void Put(uint format, byte[] bytes)
        {
            IntPtr h = GlobalAlloc(GMEM_MOVEABLE, new UIntPtr((uint)Math.Max(1, bytes.Length)));
            if (h == IntPtr.Zero) return;
            IntPtr p = GlobalLock(h);
            if (p == IntPtr.Zero) { GlobalFree(h); return; }
            Marshal.Copy(bytes, 0, p, bytes.Length);
            GlobalUnlock(h);
            if (SetClipboardData(format, h) == IntPtr.Zero) GlobalFree(h); // 성공하면 시스템이 메모리를 가진다
        }

        /// <summary>HGLOBAL로 주고받는 형식만 복사할 수 있다(GDI 핸들·표시 전용·비공개 형식 제외).</summary>
        private static bool IsGlobalMemoryFormat(uint f)
        {
            if (f == CF_BITMAP || f == CF_METAFILEPICT || f == CF_PALETTE || f == CF_ENHMETAFILE) return false;
            if (f >= 0x0080 && f <= 0x008E) return false;   // CF_OWNERDISPLAY, CF_DSP*
            if (f >= 0x0200 && f <= 0x03FF) return false;   // CF_PRIVATE*, CF_GDIOBJ*
            return true;
        }

        public void Dispose() => _owner.Dispose();

        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern bool EmptyClipboard();
        [DllImport("user32.dll")] private static extern uint EnumClipboardFormats(uint format);
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr hMem);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr h);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr h);
    }
}
