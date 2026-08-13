using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AniGames.App;

/// <summary>
/// Hôte Win32 qui épingle la fenêtre SDL du processus enfant Switch
/// (AniGames.SwitchLauncher.exe) à l'intérieur de la fenêtre WPF.
/// Aucune fenêtre externe : le jeu est rendu uniquement dans AniGames.
/// </summary>
public sealed class SwitchEmbedHost : HwndHost
{
    /// <summary>Hook de diagnostic (utilisé par les tests, null en production).</summary>
    public static Action<string>? Trace;
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;

    private const uint WS_CHILD = 0x40000000;
    private const uint WS_VISIBLE = 0x10000000;
    private const uint WS_CLIPSIBLINGS = 0x04000000;
    private const uint WS_POPUP = 0x80000000;
    private const uint WS_CAPTION = 0x00C00000;
    private const uint WS_THICKFRAME = 0x00040000;
    private const uint WS_SYSMENU = 0x00080000;
    private const uint WS_MINIMIZEBOX = 0x00020000;
    private const uint WS_MAXIMIZEBOX = 0x00010000;
    private const uint WS_BORDER = 0x00800000;

    private const uint WS_EX_APPWINDOW = 0x00040000;
    private const uint WS_EX_WINDOWEDGE = 0x00000100;
    private const uint WS_EX_DLGMODALFRAME = 0x00000001;
    private const uint WS_EX_CLIENTEDGE = 0x00000200;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private readonly IntPtr _child;
    private IntPtr _container;
    private IntPtr _windowsParent;

    public SwitchEmbedHost(IntPtr childHwnd)
    {
        _child = childHwnd;
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        Trace?.Invoke($"BuildWindowCore parent=0x{hwndParent.Handle.ToInt64():X} child=0x{_child.ToInt64():X}");

        _windowsParent = hwndParent.Handle;

        // Conteneur Win32 neutre qui sert de parent au jeu.
        _container = CreateWindowEx(
            0, "static", null!,
            WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS,
            0, 0, 10, 10,
            hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Trace?.Invoke($"container=0x{_container.ToInt64():X} lastError={Marshal.GetLastWin32Error()}");

        // Styles : fenêtre popup -> fenêtre enfant.
        uint style = (uint)GetWindowLongPtr(_child, GWL_STYLE);
        style &= ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_BORDER);
        style |= WS_CHILD | WS_CLIPSIBLINGS | WS_VISIBLE;
        SetWindowLongPtr(_child, GWL_STYLE, (IntPtr)style);

        uint exStyle = (uint)GetWindowLongPtr(_child, GWL_EXSTYLE);
        exStyle &= ~(WS_EX_APPWINDOW | WS_EX_WINDOWEDGE | WS_EX_DLGMODALFRAME | WS_EX_CLIENTEDGE);
        SetWindowLongPtr(_child, GWL_EXSTYLE, (IntPtr)exStyle);

        bool parented = SetParent(_child, _container);
        Trace?.Invoke($"SetParent={parented} lastError={Marshal.GetLastWin32Error()}");

        ResizeChild();

        return new HandleRef(this, _container);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        // Décrocher le jeu avant de détruire le conteneur (le processus enfant
        // est déjà terminé quand on arrive ici).
        SetParent(_child, IntPtr.Zero);
        if (_container != IntPtr.Zero)
        {
            DestroyWindow(_container);
            _container = IntPtr.Zero;
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        RefreshSize();
    }

    /// <summary>
    /// Force la taille du jeu sur le client de la fenêtre WPF, sans dépendre
    /// de la passe d'arrangement de WPF (qui laisse parfois le conteneur à sa
    /// taille de création). Appelé à chaque LayoutUpdated par la fenêtre.
    /// </summary>
    public void RefreshSize()
    {
        if (_windowsParent != IntPtr.Zero && _container != IntPtr.Zero && _child != IntPtr.Zero)
        {
            GetClientRect(_windowsParent, out RECT win);
            int w = Math.Max(1, win.Right - win.Left);
            int h = Math.Max(1, win.Bottom - win.Top);
            h = Math.Max(h, 1);
            SetWindowPos(_container, IntPtr.Zero, 0, 0, w, h,
                SWP_NOACTIVATE | SWP_NOZORDER | SWP_SHOWWINDOW);
        }
        ResizeChild();
    }

    private void ResizeChild()
    {
        if (_child == IntPtr.Zero || _container == IntPtr.Zero) return;

        GetClientRect(_container, out RECT rect);
        int width = Math.Max(1, rect.Right - rect.Left);
        int height = Math.Max(1, rect.Bottom - rect.Top);

        SetWindowPos(_child, IntPtr.Zero, 0, 0, width, height,
            SWP_NOACTIVATE | SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        Trace?.Invoke($"ResizeChild child={width}x{height}");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        uint dwExStyle, string lpClassName, string lpWindowName,
        uint dwStyle, int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);
}
