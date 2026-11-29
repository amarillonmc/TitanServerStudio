#include <windows.h>
#include <commctrl.h>
#include <stdio.h>
#include <string>
#include "ConfigStudioHost.h"
#include "resource.h"

namespace
{
    int reloadCount, castleCount;
    bool isCastle;
    bool nestedBlocked = true;
    HWND server;
    unsigned nestedCalls;

    bool Dispatch(int id)
    {
        if (id == IDM_OPTION_RELOAD) { ++nestedCalls; return true; }
        if (id == IDM_SHOP_RELOAD) ++reloadCount;
        else if (id == IDM_CASTLE_SIEGE_RELOAD) ++castleCount;
        else return false;
        // A native loader may pump a modal failure dialog. A second edit window
        // must not enter the loader while the first call is on the stack.
        LRESULT nested = SendMessageW(server, RegisterWindowMessageW(L"TitanServerStudio.GameServer.Reload.v1"),
                                      IDM_OPTION_RELOAD, 0);
        nestedBlocked = nestedBlocked && nested == 0;
        return true;
    }
    LRESULT CALLBACK Procedures(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp)
    {
        LRESULT result = 0;
        if (ConfigStudioHost::HandleMessage(msg, wp, lp, Dispatch, result)) return result;
        return DefWindowProcW(hwnd, msg, wp, lp);
    }
    bool ContainsCommand(HMENU menu, int cmd)
    {
        for (int i = 0; i < GetMenuItemCount(menu); ++i) {
            HMENU child = GetSubMenu(menu, i);
            if (child && ContainsCommand(child, cmd)) return true;
            if (GetMenuItemID(menu, i) == (UINT)cmd) return true;
        }
        return false;
    }

    struct FormCheck
    {
        bool save, saveReload, scope;
        int nodes;
        HWND found;
    };

    BOOL CALLBACK CheckControl(HWND control, LPARAM param)
    {
        FormCheck& check = *reinterpret_cast<FormCheck*>(param);
        wchar_t text[192] = {}, type[256] = {};
        GetWindowTextW(control, text, _countof(text));
        GetClassNameW(control, type, _countof(type));
        if (wcscmp(text, L"\u4fdd\u5b58") == 0) check.save = true;
        if (wcscmp(text, L"\u4fdd\u5b58\u5e76\u7acb\u5373 Reload") == 0) check.saveReload = true;
        if (wcsstr(type, L"COMBOBOX") && !IsWindowEnabled(control)) check.scope = true;
        if (wcsstr(type, L"SysTreeView32")) check.nodes = (int)SendMessageW(control, TVM_GETCOUNT, 0, 0);
        return TRUE;
    }

    BOOL CALLBACK CheckForm(HWND window, LPARAM param)
    {
        DWORD pid = 0;
        DWORD tid = GetWindowThreadProcessId(window, &pid);
        if (pid != GetCurrentProcessId() || tid == GetCurrentThreadId() || !IsWindowVisible(window)) return TRUE;
        wchar_t text[192] = {};
        GetWindowTextW(window, text, _countof(text));
        if (!wcsstr(text, L"Titan Server Studio") || !wcsstr(text, L"GS")) return TRUE;
        FormCheck& check = *reinterpret_cast<FormCheck*>(param);
        EnumChildWindows(window, CheckControl, param);
        if (!check.save || !check.saveReload || !check.scope || check.nodes <= 10) return TRUE;
        check.found = window;
        return FALSE;
    }
}

int ConfigStudioHost::ReadEventGate(unsigned gate)
{
    if (gate == BlueMonsters) return reloadCount ? 2 : 1;
    if (gate == SwampMonsters) return isCastle ? 2 : 0;
    return 1;
}

int wmain(int argc, wchar_t** argv)
{
    if (argc != 4 && argc != 5) return 10;
    const bool realEditor = argc == 5 && !wcscmp(argv[4], L"-editor");
    bool castle = wcscmp(argv[1], L"Castle") == 0;
    isCastle = castle;
    HMODULE product = LoadLibraryExW(argv[2], NULL, LOAD_LIBRARY_AS_DATAFILE);
    if (!product) return 11;
    HMENU menu = LoadMenuW(product, MAKEINTRESOURCEW(IDR_MENU));
    if (!menu || !ContainsCommand(menu, IDM_CONFIG_STUDIO)) return 12;
    DestroyMenu(menu);
    FreeLibrary(product);
    if (!SetCurrentDirectoryW(argv[3])) return 13;
    WNDCLASSW cls = {};
    cls.lpfnWndProc = Procedures;
    cls.hInstance = GetModuleHandleW(NULL);
    cls.lpszClassName = L"TitanStudioOfflineProbe";
    RegisterClassW(&cls);
    server = CreateWindowW(cls.lpszClassName, L"Offline GS fixture", WS_OVERLAPPEDWINDOW,
        0, 0, 320, 180, NULL, NULL, cls.hInstance, NULL);
    if (!server) return 14;
    char data[2][256] = {"..\\data\\commonserver.cfg","..\\data\\item=fixture.txt"};
    char shops[1][256] = {"..\\data\\shops\\fixture.txt"};
    char bags[1][256] = {"..\\data\\bags\\fixture.txt"};
    const UINT reload = RegisterWindowMessageW(L"TitanServerStudio.GameServer.Reload.v1");
    if (SendMessageW(server, reload, IDM_SHOP_RELOAD, 0) != 0) return 15;
    ConfigStudioHost::Initialize(server, castle, data, 2, shops, 1, bags, 1);
    ConfigStudioHost::Open(server);
    ConfigStudioHost::Open(server);
    const DWORD start = GetTickCount();
    bool completed = false;
    FormCheck check = {};
    while (!completed && GetTickCount() - start < 30000)
    {
        MSG m;
        while (PeekMessageW(&m, NULL, 0, 0, PM_REMOVE)) {
            if (m.message == WM_APP + 551) { completed = m.wParam == 1; if (!completed) return 16; }
            TranslateMessage(&m);
            DispatchMessageW(&m);
        }
        if (realEditor) {
            if (!check.found) {
                EnumWindows(CheckForm, reinterpret_cast<LPARAM>(&check));
                if (check.found) PostMessageW(check.found, WM_CLOSE, 0, 0);
            } else if (!IsWindow(check.found)) completed = true;
        }
        MsgWaitForMultipleObjects(0, NULL, FALSE, 50, QS_ALLINPUT);
    }
    ConfigStudioHost::Closing();
    if (!completed || nestedCalls != 0 || !nestedBlocked) return 17;
    if (!realEditor && (reloadCount != 1 || castleCount != (castle ? 1 : 0))) return 17;
    if (SendMessageW(server, reload, IDM_SHOP_RELOAD, 0) != 0) return 18;
    wchar_t cwd[1024] = {};
    if (!GetCurrentDirectoryW(1024, cwd) || _wcsicmp(cwd, argv[3]) != 0) return 19;
    DestroyWindow(server);
    if (realEditor) wprintf(L"%ls: production editor in server process, locked instance, %d tree nodes, save/reload buttons and close passed.\n", argv[1], check.nodes);
    else wprintf(L"%ls: built menu, in-process STA, running path snapshot, scoped synchronous reload and shutdown passed.\n", argv[1]);
    return 0;
}
