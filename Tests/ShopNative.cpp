// Links the production GS objects. Run from an isolated instance created by ShopNative.ps1.
#include "stdafx.h"
#include "GameMain.h"
#include "Shop.h"
#include "giocp.h"
#include "protocol.h"
#include "logproc.h"
#include <fstream>

static void Require(bool condition,const char* message) {
    if(!condition) {fprintf(stderr,"FAILED %s\n",message);fflush(stderr);ExitProcess(1);}
}
static void Write(const char* file,const char* data) {
    std::ofstream out(file);out<<data;Require(out.good(),"fixture write");
}
static void WriteWide(const std::wstring& file,const char* data) {
    std::ofstream out(file.c_str());out<<data;Require(out.good(),"Unicode fixture write");
}
static LRESULT CALLBACK UnexpectedDialog(int action,WPARAM wp,LPARAM lp) {
    if(action==HCBT_ACTIVATE) {
        HWND window=(HWND)wp;char klass[64]={};GetClassNameA(window,klass,sizeof(klass));
        if(!strcmp(klass,"#32770")) {
            char text[1024]={};GetDlgItemTextA(window,65535,text,sizeof(text));fprintf(stderr,"Unexpected GS dialog: %s\n",text);
            for(HWND hwnd=GetWindow(window,GW_CHILD);hwnd;hwnd=GetWindow(hwnd,GW_HWNDNEXT)){
                GetWindowTextA(hwnd,text,sizeof(text));fprintf(stderr,"%s\n",text);
            }
            fflush(stderr);ExitProcess(1);
        }
    }
    return CallNextHookEx(NULL,action,wp,lp);
}
int main() {
    SetErrorMode(SEM_FAILCRITICALERRORS|SEM_NOGPFAULTERRORBOX);
    SetWindowsHookExA(WH_CBT,UnexpectedDialog,NULL,GetCurrentThreadId());
    LogInit(0);
    Write("empty.txt","// empty stock\n");
    Write("moss.txt","0\n14 0 0 0 0 0 0 0\nend\n1\n14 0 0 0 0 0 0 0\nend\n2\n14 0 0 0 0 0 0 0\nend\n3\n14 0 0 0 0 0 0 0\nend\n4\n14 0 0 0 0 0 0 0\nend\n");
    for(int i=0;i<MAX_SHOP;i++)strcpy_s(ReadConfig.ConnShopDataFiles[i],i==21?"moss.txt":"empty.txt");
    Write("..\\SCFData\\PointsShops\\SCF_PCPoint.txt","");
    Write("..\\Data\\Shops\\Merchant.txt","14 0 2 0 0 0 0 0\n");
    const wchar_t* bagName=L"\u6d3b\u52a8 \u5956\u52b1 (84);.txt";
    const wchar_t* shopName=L"\u94c1\u5320 \u8d27\u67b6 (29);.txt";
    std::wstring bagFile=std::wstring(L"..\\Data\\EventItemBags\\")+bagName;
    std::wstring shopFile=std::wstring(L"..\\Data\\Shops\\")+shopName;
    const char* reward="0\n0 1 5 10\nend\n1\n\"Reward\" 1234 0 0 0 0 0 0\nend\n2\n14 0 3 3 0 0 0 0\nend\n";
    Write("..\\Data\\EventItemBags\\Reward.txt",reward);
    Write("StudioBindings.ini","[Shop29]\nFile=Merchant.txt\nNpc=229\nMap=0\nX=13\nY=22\n[EventBag84]\nFile=Reward.txt\nMonster=0\nMap=0\nChance=10000\n");
    ReadConfig.S6E1=ReadConfig.S6E2=1;
    Require(OpenItemScript("items.txt")!=FALSE,"real item table");
    puts("Loaded production item table");fflush(stdout);
    Require(ShopDataLoad()!=FALSE,"Shop Reload");
    Require(StudioShopAvailable(29)&&ShopC[29].m_item[0].m_Level==2,"legacy ASCII registration");
    WriteWide(shopFile,"14 0 3 0 0 0 0 0\n");WriteWide(bagFile,reward);
    Write("..\\Data\\outside.txt","14 0 3 0 0 0 0 0\n");Write("..\\Data\\outsidebag.txt",reward);
    std::wstring reg=std::wstring(L"[Shop29]\r\nFile=\"")+shopName+L"\"\r\nNpc=229\r\nMap=0\r\nX=13\r\nY=22\r\n"+
        L"[EventBag84]\r\nFile=\""+bagName+L"\"\r\nMonster=0\r\nMap=0\r\nChance=10000\r\n"+
        L"[Shop30]\r\nFile=..\\outside.txt\r\nNpc=229\r\nMap=0\r\nX=13\r\nY=23\r\n"+
        L"[EventBag85]\r\nFile=..\\outsidebag.txt\r\nMonster=0\r\nMap=0\r\nChance=10000\r\n";
    {
        std::ofstream ini("StudioBindings.ini",std::ios::binary);
        ini.write("\xff\xfe",2);ini.write((const char*)reg.data(),reg.size()*sizeof(wchar_t));Require(ini.good(),"UTF-16 registry");
    }
    ShopDataLoad();
    Require(StudioShopAvailable(29)&&!StudioShopAvailable(30)&&!StudioShopAvailable(64),"published slot range");
    Require(StudioShopAt(229,0,13,22)==29&&StudioShopAt(229,0,13,23)==-1,"location-specific binding");
    Require(ShopC[29].ItemCount==1&&ShopC[29].m_item[0].m_Type==ITEMGET(14,0)&&ShopC[29].m_item[0].m_Level==3,"actual inventory");

    // Use the normal send queue with a pending IO. No listener or socket is opened.
    puts("Loaded registered stock");fflush(stdout);
    GiocpInit();InitializeCriticalSection(&criti);
    Require(g_SimpleModulusSC.LoadEncryptionKey("enc.dat")!=FALSE,"offline server encryption table");
    const int user=OBJ_STARTUSERINDEX,dealer=2,mob=1;
    gObj[user].Type=OBJ_USER;gObj[user].m_Index=user;gObj[user].Connected=PLAYER_PLAYING;gObj[user].CloseType=-1;
    static CItem inventory[255];static BYTE inventoryMap[255];memset(inventoryMap,255,sizeof(inventoryMap));
    gObj[user].X=13;gObj[user].Y=22;gObj[user].MapNumber=0;
    gObj[user].pInventory=gObj[user].Inventory1=inventory;gObj[user].pInventoryMap=gObj[user].InventoryMap1=inventoryMap;
    static _PER_SOCKET_CONTEXT socketContext={};socketContext.IOContext[1].nWaitIO=1;gObj[user].PerSocketContext=&socketContext;
    gObj[dealer].Type=OBJ_NPC;gObj[dealer].ShopNumber=-1;gObj[dealer].Class=229;gObj[dealer].MapNumber=0;
    gObj[dealer].X=gObj[dealer].StartX=13;gObj[dealer].Y=gObj[dealer].StartY=22;
    PMSG_TALKREQUEST req={};req.NumberL=dealer;CGTalkRequestRecv(&req,user);
    Require(gObj[user].TargetShopNumber==29&&gObj[user].m_IfState.type==3,"real NPC interaction");
    const _PER_IO_CONTEXT& send=socketContext.IOContext[1];bool packet=false;
    for(int i=0;i+6+ShopC[29].SendItemDataLen<=send.nSecondOfs;i++) {
        const unsigned char* p=(unsigned char*)&send.BufferSecond[i];
        if(p[0]==0xc2&&p[3]==0x31&&p[5]==1&&memcmp(p+6,ShopC[29].SendItemData,ShopC[29].SendItemDataLen)==0)packet=true;
    }
    Require(packet,"real stock packet contains the registered inventory");
    gObj[user].Money=1000000;gObj[user].m_PacketCheckTime=GetTickCount()-301;
    PMSG_BUYREQUEST buy={};buy.Pos=0;CGBuyRequestRecv(&buy,user);
    bool purchased=false;for(int i=0;i<255;++i)if(inventory[i].m_Type==ITEMGET(14,0)&&inventory[i].m_Level==3)purchased=true;
    Require(purchased && gObj[user].Money==1000000-ShopC[29].m_item[0].m_BuyMoney,"real purchase updates inventory and Zen");
    WriteWide(shopFile,"14 1 1 0 0 0 0 0\n");ShopDataLoad();
    Require(ShopC[29].m_item[0].m_Type==ITEMGET(14,1),"live stock replacement");

    CItemBagEx bag;bool maps=false;CItem picked;int idx=-1;
    Require(bag.ReadStudioBag(bagFile,maps)&&maps&&bag.PickItem(picked,idx)&&idx==0,"native extended drop parser");
    Require(picked.m_Type==ITEMGET(14,0)&&picked.m_Level==3,"native item roll");
    LoadStudioBags();
    MapClass& map=MapC[0];map.thisMapNumber=0;map.m_width=map.m_height=256;
    map.m_attrbuf=(LPBYTE)GlobalAlloc(GPTR,65536);map.m_ItemCount=0;map.m_cItem[0].Clear();
    gObj[mob].m_Index=mob;gObj[mob].Type=OBJ_MONSTER;gObj[mob].Class=0;gObj[mob].m_RecallMon=-1;
    gObj[mob].X=13;gObj[mob].Y=22;gObj[mob].Level=4;
    StudioMonsterDrops(&gObj[mob],&gObj[user]);Require(map.m_ItemCount==0,"map's minimum monster level");
    gObj[mob].Level=5;StudioMonsterDrops(&gObj[mob],&gObj[user]);
    Require(map.m_ItemCount==1&&map.m_cItem[0].m_SellMoney==1234,"monster reward reaches game map");
    WritePrivateProfileStringA("EventBag84","Chance","0",".\\StudioBindings.ini");LoadStudioBags();StudioMonsterDrops(&gObj[mob],&gObj[user]);
    Require(map.m_ItemCount==1,"zero chance takes effect on next kill");
    puts("PASS real GS objects: ASCII and Unicode registrations, traversal rejected, NPC talk, stock packet, inventory purchase, refreshed stock, item roll, map/level-filtered monster reward and zero chance");fflush(stdout);
    ExitProcess(0);
}
