#define UNICODE
#define _UNICODE
#include <windows.h>
#include <cstdio>
#include <string>

namespace {
    std::wstring mode, directory, logFile;
    bool castle;
    void Log(unsigned int id)
    {
        FILE* file=nullptr;
        if (_wfopen_s(&file, logFile.c_str(), L"a")==0) { fprintf(file,"%u\n",id); fclose(file); }
    }
    LRESULT CALLBACK Window(HWND window, UINT message, WPARAM w, LPARAM l)
    {
        static UINT profile=RegisterWindowMessage(L"TitanServerStudio.GameServer.Profile.v1");
        static UINT reload=RegisterWindowMessage(L"TitanServerStudio.GameServer.Reload.v1");
        static UINT binding=RegisterWindowMessage(L"TitanServerStudio.GameServer.Binding.v1");
        if(mode==L"modern" && message==binding){
            const std::wstring path=w==0?L"..\\data\\commonserver.cfg":w==7?L"..\\data\\lang\\Message.txt":w==10?L"..\\data\\spawn.txt":
                w==256?L"..\\data\\\u5546\u5e97\\store.txt":w==512?L"..\\data\\bag.txt":L"";
            if(l==-1)return path.size()+1;
            return l>=0 && (size_t)l<path.size()?path[(size_t)l]:0;
        }
        if (mode==L"modern" && message==profile) {
            if (w==0) return castle?2:1;
            if (w==1) return directory.size();
            if (w==2 && (size_t)l<directory.size()) return directory[(size_t)l];
            if (w==3) return 1;
        }
        if (mode==L"modern" && message==reload) { Log((unsigned int)w+100000); return 1; }
        if (message==WM_COMMAND) { Log(LOWORD(w)); return 0; }
        if (message==WM_DESTROY) { PostQuitMessage(0); return 0; }
        return DefWindowProc(window,message,w,l);
    }
}

// This process instantiates the native menu resource as data. It never executes server code.
int wmain(int argc, wchar_t** argv)
{
    if (argc!=6) return 1;
    auto instance=GetModuleHandle(nullptr);
    HMODULE g=LoadLibraryEx(argv[1],nullptr,LOAD_LIBRARY_AS_DATAFILE|LOAD_LIBRARY_AS_IMAGE_RESOURCE);
    if (!g) return 2;
    HMENU menu=LoadMenu(g,MAKEINTRESOURCE(109));
    if (!menu) return 3;
    mode=argv[2];castle=std::wstring(argv[3])==L"C";directory=argv[4];logFile=argv[5];
    if (mode!=L"unready") RemoveMenu(menu,32838,MF_BYCOMMAND);
    if (mode==L"unready" && GetMenuState(menu,32838,MF_BYCOMMAND)==(UINT)-1)
        AppendMenu(menu,MF_STRING,32838,L"Edit reloadable settings...");
    if (mode==L"disabled") EnableMenuItem(menu,32775,MF_BYCOMMAND|MF_GRAYED);
    if (mode==L"wrongmenu") ModifyMenu(menu,32772,MF_BYCOMMAND|MF_STRING,32772,L"Unrelated command");
    WNDCLASS cls={};cls.hInstance=instance;cls.lpfnWndProc=Window;cls.lpszClassName=L"GAMESERVER";
    RegisterClass(&cls);
    HWND hwnd=CreateWindow(cls.lpszClassName,castle?L"Fixture [CastleSiege] [1][2][3]":L"Fixture [1][2][3]",
        WS_OVERLAPPEDWINDOW|WS_VISIBLE,CW_USEDEFAULT,CW_USEDEFAULT,640,480,nullptr,menu,instance,nullptr);
    if (!hwnd) return 4;
    MSG msg;while(GetMessage(&msg,nullptr,0,0)>0){TranslateMessage(&msg);DispatchMessage(&msg);}
    FreeLibrary(g);return 0;
}
