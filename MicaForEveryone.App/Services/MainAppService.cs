using MicaForEveryone.App.Helpers;
using MicaForEveryone.App.Views;
using Microsoft.UI;
using Microsoft.UI.Content;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using TerraFX.Interop.Windows;
using Windows.Foundation;
using WinRT;
using WinRT.Interop;
using static TerraFX.Interop.Windows.Windows;

namespace MicaForEveryone.App.Services;

public sealed unsafe partial class MainAppService
{
    XamlIsland? _source;
    HWND _mainWnd;
    SettingsWindow? _window;
    private uint _taskbarCreatedMessage;
    private NOTIFYICONDATAW* _notifyIconData;

    IExperimentalAPIInvoker? invoker;

    bool acceleratedSuccessful = false;

    public void Initialize()
    {
        HINSTANCE instance = GetModuleHandleW(null);
        HICON largeIcon, smallIcon;
        LoadIconMetric(instance, IDI.IDI_APPLICATION, (int)_LI_METRIC.LIM_LARGE, &largeIcon);
        LoadIconMetric(instance, IDI.IDI_APPLICATION, (int)_LI_METRIC.LIM_SMALL, &smallIcon);

        fixed (char* lpClassName = "MicaForEveryoneNotificationIcon")
        {
            WNDCLASSEXW wndClass = new()
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = CS.CS_HREDRAW | CS.CS_VREDRAW,
                lpfnWndProc = &WindowProc,
                hInstance = instance,
                hCursor = HCURSOR.NULL,
                lpszClassName = lpClassName,
                lpszMenuName = null,
                hIcon = largeIcon,
                hIconSm = smallIcon,
                cbClsExtra = 0,
                cbWndExtra = 0,
                hbrBackground = HBRUSH.NULL
            };

            RegisterClassExW(&wndClass);
        }
        nint gcHandlePtr = GCHandle.ToIntPtr(GCHandle.Alloc(this));

        fixed (char* lpWindowTitle = "MicaForEveryoneNotificationIcon")
        {
            _mainWnd = CreateWindowExW(WS.WS_EX_NOACTIVATE | WS.WS_EX_TOPMOST | WS.WS_EX_TOOLWINDOW, lpWindowTitle, null, WS.WS_POPUPWINDOW, 0, 0, 0, 0, HWND.NULL, HMENU.NULL, instance, gcHandlePtr.ToPointer());
        }
        var rgn = CreateRectRgn(0, 0, 0, 0);
        SetWindowRgn(_mainWnd, rgn, false);
        ShowWindow(_mainWnd, 5);

        fixed (char* lpWindowMessage = "TaskbarCreated")
        {
            _taskbarCreatedMessage = RegisterWindowMessageW(lpWindowMessage);
        }

        Test();

        new Thread(() =>
        {
            while (true)
            {
                GCHelper.Collect(_window is not null);
                Thread.Sleep(2000);
            }
        }).Start();
    }

    public void ActivateSettings()
    {
        _window ??= new SettingsWindow();
        _window.Closed += _window_Closed;
        _window.Activate();
        HWND hwnd = new HWND((void*)WindowNative.GetWindowHandle(_window));
        SetForegroundWindow(hwnd);
    }

    [DynamicWindowsRuntimeCast(typeof(Window))]
    private void _window_Closed(object sender, WindowEventArgs args)
    {
        ((Window)sender).Closed -= _window_Closed;
        _window = null;
    }

    public void Shutdown()
    {
        _window?.Close();

        if (invoker is not null)
        {
            invoker.Invoke("UnregisterAcceleratedTileLaunch", null);
        }

        DestroyWindow(_mainWnd);
    }

    [UnmanagedCallersOnly]
    [DynamicWindowsRuntimeCast(typeof(MenuFlyout))]
    private static LRESULT WindowProc(HWND hWnd, uint Msg, WPARAM wParam, LPARAM lParam)
    {
        switch (Msg)
        {
            case 1:
                {
                    HICON smallIcon;
                    LoadIconMetric(GetModuleHandleW(null), IDI.IDI_APPLICATION, (int)_LI_METRIC.LIM_SMALL, &smallIcon);

                    CREATESTRUCTW* lpCreateStruct = (CREATESTRUCTW*)&lParam;
                    nint gcHandlePtr = *(nint*)lpCreateStruct->lpCreateParams;
                    var gc = GCHandle.FromIntPtr(gcHandlePtr);
                    var appService = (MainAppService)(gc.Target!);
                    appService._source = new();
                    var thing = Win32Interop.GetWindowIdFromWindow(new IntPtr(hWnd.Value));

                    DesktopChildSiteBridge bridge = DesktopChildSiteBridge.CreateWithDispatcherQueue(DispatcherQueue.GetForCurrentThread(), thing);
                    appService._source.Content = new TrayIconPage();
                    bridge.Connect(appService._source.ContentIsland);
                    bridge.ResizePolicy = ContentSizePolicy.ResizeContentToParentWindow;
                    bridge.Show();

                    SetWindowLongPtrW(hWnd, GWL.GWL_USERDATA, gcHandlePtr);

                    NOTIFYICONDATAW* notifyIconData = appService._notifyIconData = (NOTIFYICONDATAW*)NativeMemory.AllocZeroed((nuint)sizeof(NOTIFYICONDATAW));
                    notifyIconData->hWnd = hWnd;
                    notifyIconData->guidItem = new Guid([0xA0, 0x23, 0x5A, 0x9F, 0xC6, 0xB6, 0x41, 0x89, 0xAE, 0x4B, 0xAC, 0x00, 0x9F, 0xC6, 0x78, 0x7C]);
                    notifyIconData->cbSize = (uint)sizeof(NOTIFYICONDATAW);
                    notifyIconData->hIcon = smallIcon;
                    notifyIconData->uVersion = 4;
                    notifyIconData->uCallbackMessage = WM.WM_APP + 1;

                    // Currently, we can't show a tool tip for the app name,
                    // so we just tell Windows to show it for us.
                    // It might look a bit ugly, but it works.
                    notifyIconData->uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP | NIF_GUID | NIF_SHOWTIP;
                    "Mica For Everyone".CopyTo(MemoryMarshal.CreateSpan(ref notifyIconData->szTip[0], 128));
                    Shell_NotifyIconW(NIM_ADD, notifyIconData);
                    Shell_NotifyIconW(NIM_SETVERSION, notifyIconData);
                    break;
                }

            case WM.WM_APP + 1:
                {
                    RECT iconRect;
                    NOTIFYICONIDENTIFIER id = new NOTIFYICONIDENTIFIER()
                    {
                        cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER),
                        uID = 1,
                        hWnd = hWnd
                    };
                    Shell_NotifyIconGetRect(&id, &iconRect);
                    HMONITOR monitor = MonitorFromRect(&iconRect, MONITOR.MONITOR_DEFAULTTONULL);
                    MONITORINFO monitorInfo;
                    bool monitorSuccessful = false;
                    int? workBottom = null;

                    if (monitor != HMONITOR.NULL && (monitorSuccessful = GetMonitorInfoW(monitor, &monitorInfo)))
                        if ((workBottom = monitorInfo.rcWork.bottom) < iconRect.bottom)
                            iconRect.top = workBottom.Value - 1;

                    SetWindowPos(hWnd, HWND.NULL, iconRect.left, iconRect.top, iconRect.right - iconRect.left, iconRect.bottom - iconRect.left, SWP.SWP_NOACTIVATE | SWP.SWP_NOZORDER);

                    var pointer = GetWindowLongPtrW(hWnd, GWL.GWL_USERDATA);
                    var gc = GCHandle.FromIntPtr(pointer);
                    var appService = (MainAppService)(gc.Target!);

                    switch (LOWORD(lParam))
                    {
                        case WM.WM_CONTEXTMENU:
                            var scaleFactor = GetDpiForWindow(hWnd) / 96f;
                            SetForegroundWindow(hWnd);

                            Point point = new(
                                GET_X_LPARAM(new((nint)wParam.Value)),
                                GET_Y_LPARAM(new((nint)wParam.Value))
                            );

                            point = new(
                                (point.X - iconRect.left) / scaleFactor,
                                (point.Y - iconRect.top) / scaleFactor
                            );

                            var page = (TrayIconPage)(appService._source!.Content);
                            ((MenuFlyout)page.ContextFlyout).ShowAt(page, point);
                            break;

                        case NIN_SELECT:
                        case NIN_KEYSELECT:
                            appService.ActivateSettings();
                            break;

                    }
                    break;
                }

            case WM.WM_DESTROY:
                {
                    var pointer = GetWindowLongPtrW(hWnd, GWL.GWL_USERDATA);
                    var gc = GCHandle.FromIntPtr(pointer);
                    var appService = (MainAppService)(gc.Target!);

                    NativeMemory.Free(appService._notifyIconData);

                    appService._source?.Dispose();
                    appService._source = null;

                    gc.Free();

                    PostQuitMessage(0);
                    break;
                }

            case WM.WM_APP + 2:
                {
                    var pointer = GetWindowLongPtrW(hWnd, GWL.GWL_USERDATA);
                    var gc = GCHandle.FromIntPtr(pointer);
                    var appService = (MainAppService)(gc.Target!);
                    appService.ActivateSettings();
                    break;
                }

            default:
                {
                    var pointer = GetWindowLongPtrW(hWnd, GWL.GWL_USERDATA);
                    if (pointer == IntPtr.Zero)
                        break;
                    var gc = GCHandle.FromIntPtr(pointer);
                    var appService = (MainAppService?)(gc.Target);
                    if (Msg == appService?._taskbarCreatedMessage)
                    {
                        if (!Shell_NotifyIconW(NIM_MODIFY, appService._notifyIconData))
                        {
                            Shell_NotifyIconW(NIM_ADD, appService._notifyIconData);
                            Shell_NotifyIconW(NIM_SETVERSION, appService._notifyIconData);
                        }
                        return 0;
                    }
                    break;
                }
        }
        return DefWindowProcW(hWnd, Msg, wParam, lParam);
    }

    private void Test()
    {
        const string feature = "com.microsoft.windows.acceleratedlaunch.1";
        var a = Windows.ApplicationModel.LimitedAccessFeatures.TryUnlockFeature(
            feature,
            FeatureTokenGenerator.GenerateTokenFromFeatureId(feature),
            FeatureTokenGenerator.GenerateAttestation(feature));

        void* invokerPtr;
        Marshal.ThrowExceptionForHR(CoCreateInstance(
            IExperimentalAPIInvoker.CLSID,
            null,
            (uint)CLSCTX.CLSCTX_INPROC_SERVER,
            IExperimentalAPIInvoker.IID,
            &invokerPtr));
        invoker = ComInterfaceMarshaller<IExperimentalAPIInvoker>.ConvertToManaged(invokerPtr)!;
        Marshal.Release((nint)invokerPtr);

        bool test = invoker.IsSupported("RegisterAcceleratedTileLaunch");

        using ComPtr<INamedPropertyStore> args = default;

        Marshal.ThrowExceptionForHR(PSCreateMemoryPropertyStore(__uuidof<INamedPropertyStore>(), (void**)args.GetAddressOf()));

        fixed (char* twName = "targetWindow")
        fixed (char* midName = "messageId")
        {
            PROPVARIANT targetWindowParam;
            Marshal.ThrowExceptionForHR(InitPropVariantFromInt64(_mainWnd, &targetWindowParam));
            Marshal.ThrowExceptionForHR(args.Get()->SetNamedValue(twName, &targetWindowParam));

            PROPVARIANT messageIdParam;
            Marshal.ThrowExceptionForHR(InitPropVariantFromUInt32(WM.WM_APP + 2, &messageIdParam));
            Marshal.ThrowExceptionForHR(args.Get()->SetNamedValue(midName, &messageIdParam));

            acceleratedSuccessful = invoker.Invoke("RegisterAcceleratedTileLaunch", args.Get());
        }
    }
}

[Guid("6fb3e48c-ba77-4f80-b9c9-77635a08a7f8")]
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
partial interface IExperimentalAPIInvoker
{
    [GuidRVAGen.Guid("81AF2611-E262-4090-A15B-C08895B1A0F0")]
    public static unsafe partial Guid* CLSID { get; }

    [GuidRVAGen.Guid("6fb3e48c-ba77-4f80-b9c9-77635a08a7f8")]
    public static unsafe partial Guid* IID { get; }

    [return: MarshalAs(UnmanagedType.Bool)]
    bool IsSupported(string methodName);

    [return: MarshalAs(UnmanagedType.Bool)]
    unsafe bool Invoke(string methodName, INamedPropertyStore* args);
}