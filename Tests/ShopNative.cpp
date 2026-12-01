// Links the production GS objects. Run from an isolated instance created by ShopNative.ps1.
#include "stdafx.h"
#include "GameMain.h"
#include "gObjMonster.h"
#include "ChaosBox.h"
#include "MapServerManager.h"
#include "ObjCherryBlossom.h"
#include "Shop.h"
#include "giocp.h"
#include "protocol.h"
#include "logproc.h"
#include <fstream>
#include <sstream>

static void Require(bool condition,const char* message) {
    if(!condition) {fprintf(stderr,"FAILED %s\n",message);fflush(stderr);ExitProcess(1);}
}
static void Write(const char* file,const char* data) {
    std::ofstream out(file);out<<data;Require(out.good(),"fixture write");
}
static void WriteWide(const std::wstring& file,const char* data) {
    std::ofstream out(file.c_str());out<<data;Require(out.good(),"Unicode fixture write");
}
static void SetBinding(const wchar_t* section,const wchar_t* key,const wchar_t* value) {
    Require(WritePrivateProfileStringW(section,key,value,L".\\StudioBindings.ini")!=FALSE,"edit merchant registry");
}
static void SpawnNpc(int index,int npc,BYTE map,BYTE x,BYTE y) {
    int pos=gMSetBase.m_Count++;
    MONSTER_POSITION& spawn=gMSetBase.m_Mp[pos];
    spawn.m_ArrangeType=0;
    spawn.m_Type=npc;
    spawn.m_MapNumber=map;
    spawn.m_X=x;
    spawn.m_Y=y;
    gObj[index].m_Index=index;
    Require(gObjSetPosMonster(index,pos)!=FALSE,"fixed MonsterSetBase spawn");
    Require(gObjSetMonster(index,npc,"ShopNative")!=FALSE && gObj[index].Type==OBJ_NPC,"spawn a production NPC class");
}
static void Talk(int user,int dealer) {
    gObj[user].MapNumber=gObj[dealer].MapNumber;
    gObj[user].X=gObj[dealer].X;
    gObj[user].Y=gObj[dealer].Y;
    gObj[user].m_PacketCheckTime=GetTickCount()-301;
    PMSG_TALKREQUEST req={};
    req.NumberH=SET_NUMBERH(dealer);
    req.NumberL=SET_NUMBERL(dealer);
    CGTalkRequestRecv(&req,user);
}
static void Buy(int user) {
    gObj[user].m_PacketCheckTime=GetTickCount()-301;
    PMSG_BUYREQUEST buy={};
    CGBuyRequestRecv(&buy,user);
}
static void Sell(int user,int pos) {
    gObj[user].m_PacketCheckTime=GetTickCount()-301;
    PMSG_SELLREQUEST sell={};
    sell.Pos=static_cast<BYTE>(pos);
    CGSellRequestRecv(&sell,user);
}
static void ShopVisit(int user,int dealer,int slot,int item,int level,int secondItem=-1) {
    auto& player=gObj[user];
    auto& send=player.PerSocketContext->IOContext[1];
    send.nSecondOfs=0;
    Talk(user,dealer);
    Require(player.TargetShopNumber==slot && player.m_IfState.use && player.m_IfState.type==3,"open the shop assigned to this spawn");
    const CShop& stock=ShopC[slot];
    Require(stock.ItemCount==(secondItem==-1?1:2) && stock.m_item[0].m_Type==item && stock.m_item[0].m_Level==level,"expected merchant inventory");
    if(secondItem!=-1) {
        bool found=false;
        for(const CItem& product : stock.m_item)if(product.m_Type==secondItem)found=true;
        Require(found,"second product in this merchant's inventory");
    }
    bool packet=false;
    for(int i=0;i+6+stock.SendItemDataLen<=send.nSecondOfs;i++) {
        const unsigned char* p=&send.BufferSecond[i];
        if(p[0]==0xc2 && p[3]==0x31 && p[5]==stock.ItemCount && memcmp(p+6,stock.SendItemData,stock.SendItemDataLen)==0)packet=true;
    }
    Require(packet,"stock packet contains this merchant's item");
    const int before=player.Money;
    Buy(user);
    int pos=INVENTORY_BAG_START;
    for(;pos<ReadConfig.MAIN_INVENTORY_SIZE(user,false);++pos) {
        if(player.pInventory[pos].m_Type==item && player.pInventory[pos].m_Level==level)break;
    }
    Require(pos<ReadConfig.MAIN_INVENTORY_SIZE(user,false) && player.Money==before-stock.m_item[0].m_BuyMoney,"buy the displayed item for its Zen price");
    const int afterBuy=player.Money;
    player.pInventory[pos].Value();
    const int sellPrice=player.pInventory[pos].m_SellMoney;
    Sell(user,pos);
    Require(!player.pInventory[pos].IsItem() && player.Money==afterBuy+sellPrice,"sell the item at the open merchant");
    CGCloseWindow(user);
    Require(!player.m_IfState.use && player.TargetShopNumber==-1,"close the merchant");
}
// Exercise the local normal GS configuration from copies of its operator-managed files.
static void CheckLocal450(int user) {
    Require(CopyFileA("deployed.ini","StudioBindings.ini",FALSE)!=FALSE,"use the deployed shop registry");
    Require(ShopDataLoad()!=FALSE,"load deployed stock");
    gGameServerCode=GetPrivateProfileIntA("GameServerInfo","ServerCode",-1,".\\serverinfo.dat");
    Require(g_MapServerManager.LoadData("mapserver.dat")!=FALSE,"load deployed map ownership");
    gMSetBase.LoadSetBase("positions.txt");
    struct Location { int map,x,y; };
    const Location locations[]={{0,138,127},{2,219,72},{3,179,126}};
    const int first=10;
    for(int i=0;i<3;i++) {
        const Location& location=locations[i];
        int pos=-1;
        for(int p=0;p<gMSetBase.m_Count;p++) {
            const MONSTER_POSITION& spawn=gMSetBase.m_Mp[p];
            if(spawn.m_ArrangeType!=0 || spawn.m_Type!=450 || spawn.m_MapNumber!=location.map ||
               spawn.m_X!=location.x || spawn.m_Y!=location.y)continue;
            Require(pos==-1,"one deployed 450 per expected fixed spawn");
            pos=p;
        }
        Require(pos>=0,"450 present in the deployed normal server spawn table");
        const int index=first+i;
        gObj[index].m_Index=index;
        Require(gObjSetPosMonster(index,pos) && gObjSetMonster(index,450,"ShopNative") && gObj[index].Type==OBJ_NPC,
                "spawn 450 from the deployed position record");
    }
    ShopVisit(user,first,29,ITEMGET(14,1),0,ITEMGET(14,4));
    puts("PASS Lorencia 450 (138,127): small healing and mana potions; purchased healing potion");
    ShopVisit(user,first+1,30,ITEMGET(1,2),0,ITEMGET(6,1));
    puts("PASS Devias 450 (219,72): double axe and horn shield; purchased double axe");

    CherryBlossom.Read(".\\blossom.ini");
    bCanChaosBox=GetPrivateProfileIntA("GameServerInfo","ChaosBox",0,".\\common.cfg");
    std::vector<CItem> warehouse(ReadConfig.WAREHOUSE_SIZE(user,false));
    gObj[user].pWarehouse=warehouse.data();
    auto& send=gObj[user].PerSocketContext->IOContext[1];
    send.nSecondOfs=0;
    Talk(user,first+2);
    Require(gObj[user].TargetShopNumber==111 && gObj[user].m_IfState.use && gObj[user].m_IfState.type==7,
            "Noria 450 opened the original mixing interface");
    const BYTE* packet=send.BufferSecond;
    Require(send.nSecondOfs>=2 && packet[0]==0xc3 && packet[1]==send.nSecondOfs,"Noria sent only the encrypted talk reply");
    CSimpleModulus client;
    Require(client.LoadDecryptionKey("client-dec.dat")!=FALSE,"load matching client receive table");
    BYTE reply[256]={};
    Require(client.Decrypt(reply,send.BufferSecond+2,packet[1]-2)==sizeof(PMSG_TALKRESULT)-1 &&
            reply[1]==0x30 && reply[2]==22,"original Cherry Blossom dialog result 22");
    puts("PASS Noria 450 (179,126): native Cherry Blossom mix window; talk result 22");

    std::ifstream table("blossom-rewards.txt");
    std::set<int> rewards;
    for(std::string line;std::getline(table,line);) {
        std::istringstream row(line);
        int group,index;
        if(row>>group>>index)rewards.insert(ITEMGET(group,index));
    }
    Require(!rewards.empty(),"deployed Cherry Blossom reward table contains items");
    CherryBlossom.ReadItems("blossom-rewards.txt");
    Require(ChaosBoxInit(&gObj[user])!=FALSE,"initialize mixing box");
    CItem branch;
    branch.m_Durability=255;
    branch.Convert(ITEMGET(14,90),0,0,0,0,0,0,CURRENT_DB_VERSION);
    Require(gObjChaosBoxInsertItemPos(user,branch,1,-1)==1,"place a full golden cherry blossom branch in the mixing box");
    gObjChaosItemSet(user,1,1);
    send.nSecondOfs=0;
    PMSG_CHAOSMIX mix={};
    mix.Type=CHAOS_TYPE_CHERRYBLOSSOM;
    CGChaosBoxItemMixButtonClick(&mix,user);
    CItem& reward=gObj[user].pChaosBox[0];
    Require(reward.IsItem() && rewards.count(reward.m_Type)==1,"actual mix yielded an item from the deployed reward table");
    for(int i=1;i<CHAOS_BOX_SIZE;i++)Require(!gObj[user].pChaosBox[i].IsItem(),"the recipe consumed the branch");
    BYTE rewardInfo[MAX_ITEM_INFO];
    ItemByteConvert(rewardInfo,reward);
    Require(send.nSecondOfs==sizeof(PMSG_CHAOSMIXRESULT) && packet[0]==0xc1 && packet[2]==0x86 &&
            packet[3]==CB_SUCCESS && !memcmp(packet+4,rewardInfo,sizeof(rewardInfo)),"success packet contains the actual reward");
    printf("PASS Cherry Blossom mix: consumed (14,90) durability 255, produced (%d,%d) %s level %d; result %d\n",
           ITEM_GET_TYPE(reward.m_Type),ITEM_GET_INDEX(reward.m_Type),reward.GetName(),reward.m_Level,packet[3]);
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
    Write("original.txt","14 3 0 0 0 0 0 0\n");
    strcpy_s(ReadConfig.ConnShopDataFiles[0],"original.txt");
    Write("..\\SCFData\\PointsShops\\SCF_PCPoint.txt","");
    Write("..\\Data\\Shops\\Merchant.txt","14 0 2 0 0 0 0 0\n");
    Write("..\\Data\\Shops\\Second.txt","14 1 1 0 0 0 0 0\n");
    Write("..\\Data\\Shops\\Third.txt","14 2 2 0 0 0 0 0\n");
    const wchar_t* bagName=L"\u6d3b\u52a8 \u5956\u52b1 (84);.txt";
    const wchar_t* shopName=L"\u94c1\u5320 \u8d27\u67b6 (29);.txt";
    std::wstring bagFile=std::wstring(L"..\\Data\\EventItemBags\\")+bagName;
    std::wstring shopFile=std::wstring(L"..\\Data\\Shops\\")+shopName;
    const char* reward="0\n0 1 5 10\nend\n1\n\"Reward\" 1234 0 0 0 0 0 0\nend\n2\n14 0 3 3 0 0 0 0\nend\n";
    Write("..\\Data\\EventItemBags\\Reward.txt",reward);
    Write("StudioBindings.ini","[Shop29]\nFile=Merchant.txt\nNpc=229\nMap=0\nX=13\nY=22\n[EventBag84]\nFile=Reward.txt\nMonster=0\nMap=0\nChance=10000\n");
    ReadConfig.S6E1=ReadConfig.S6E2=1;
    ReadConfig.Character(".\\character.ini");
    Require(OpenItemScript("items.txt")!=FALSE,"real item table");
    gMAttr.LoadAttr("monsters.txt");
    puts("Loaded production item table");fflush(stdout);
    Require(ShopDataLoad()!=FALSE,"Shop Reload");
    Require(StudioShopAvailable(29)&&ShopC[29].m_item[0].m_Level==2,"legacy ASCII registration");
    WriteWide(shopFile,"14 0 3 0 0 0 0 0\n");WriteWide(bagFile,reward);
    Write("..\\Data\\outside.txt","14 0 3 0 0 0 0 0\n");Write("..\\Data\\outsidebag.txt",reward);
    std::wstring reg=std::wstring(L"[Shop29]\r\nFile=\"")+shopName+L"\"\r\nNpc=229\r\nMap=0\r\nX=13\r\nY=22\r\n"+
        L"[EventBag84]\r\nFile=\""+bagName+L"\"\r\nMonster=0\r\nMap=0\r\nChance=10000\r\n"+
        L"[Shop30]\r\nFile=..\\outside.txt\r\nNpc=229\r\nMap=0\r\nX=13\r\nY=23\r\n"+
        L"[Shop31]\r\nFile=Second.txt\r\nNpc=229\r\nMap=2\r\nX=13\r\nY=22\r\n"+
        L"[Shop32]\r\nFile=Third.txt\r\nNpc=229\r\nMap=0\r\nX=14\r\nY=22\r\n"+
        L"[Shop33]\r\nFile=Third.txt\r\nNpc=229\r\nMap=invalid\r\nX=99\r\nY=22\r\n"+
        L"[EventBag85]\r\nFile=..\\outsidebag.txt\r\nMonster=0\r\nMap=0\r\nChance=10000\r\n";
    {
        std::ofstream ini("StudioBindings.ini",std::ios::binary);
        ini.write("\xff\xfe",2);ini.write((const char*)reg.data(),reg.size()*sizeof(wchar_t));Require(ini.good(),"UTF-16 registry");
    }
    ShopDataLoad();
    Require(StudioShopAvailable(29)&&!StudioShopAvailable(30)&&!StudioShopAvailable(64),"published slot range");
    Require(!StudioShopAvailable(33) && StudioShopAt(229,0,99,22)==-1,"malformed map cannot become Lorencia");
    Require(StudioShopAt(229,0,13,22)==29&&StudioShopAt(229,0,13,23)==-1,"location-specific binding");
    Require(ShopC[29].ItemCount==1&&ShopC[29].m_item[0].m_Type==ITEMGET(14,0)&&ShopC[29].m_item[0].m_Level==3,"actual inventory");

    // Use the normal send queue with a pending IO. No listener or socket is opened.
    puts("Loaded registered stock");fflush(stdout);
    GiocpInit();InitializeCriticalSection(&criti);
    Require(g_SimpleModulusSC.LoadEncryptionKey("enc.dat")!=FALSE,"offline server encryption table");
    const int user=OBJ_STARTUSERINDEX,dealer=2,deviasDealer=3,neighbor=4,smith=5,roaming=6,mob=1;
    gObj[user].Type=OBJ_USER;gObj[user].m_Index=user;gObj[user].Connected=PLAYER_PLAYING;gObj[user].CloseType=-1;
    static CItem inventory[255];static BYTE inventoryMap[255];memset(inventoryMap,255,sizeof(inventoryMap));
    gObj[user].CloseCount=-1;
    gObj[user].Money=1000000;
    gObj[user].Level=1;
    static MASTERCHARINFO master;
    static CMagicInf magic[MAGIC_SIZE];
    gObj[user].MasterCharacterInfo=&master;
    gObj[user].Magic=magic;
    gObj[user].pInventory=gObj[user].Inventory1=inventory;gObj[user].pInventoryMap=gObj[user].InventoryMap1=inventoryMap;
    static _PER_SOCKET_CONTEXT socketContext={};socketContext.IOContext[1].nWaitIO=1;gObj[user].PerSocketContext=&socketContext;
    for(int id : {0,2,3}) {
        MapC[id].thisMapNumber=id;
        MapC[id].m_width=MapC[id].m_height=256;
        MapC[id].m_attrbuf=(LPBYTE)GlobalAlloc(GPTR,65536);
        Require(MapC[id].m_attrbuf!=NULL,"test map terrain");
    }
    SpawnNpc(dealer,229,0,13,22);
    SpawnNpc(deviasDealer,229,2,13,22);
    SpawnNpc(neighbor,229,0,14,22);
    SpawnNpc(smith,251,0,13,22);
    SpawnNpc(roaming,229,0,13,23);
    ShopVisit(user,dealer,29,ITEMGET(14,0),3);
    ShopVisit(user,deviasDealer,31,ITEMGET(14,1),1);
    ShopVisit(user,neighbor,32,ITEMGET(14,2),2);
    ShopVisit(user,smith,0,ITEMGET(14,3),0);

    gQuestNPCTeleportTime=0;
    gQuestNpcTeleport.Run(dealer);
    Require(gObj[dealer].MapNumber==0 && gObj[dealer].X==13 && gObj[dealer].Y==22,"bound Marlon stays at his shop");
    // Marlon's normal teleport overwrites StartX/StartY as well as his current position.
    // A roaming copy visiting the exact shop tile still belongs to its own spawn.
    gObj[roaming].Y=gObj[roaming].StartY=22;
    Require(StudioShopForNpc(gObj[roaming])==-1,"visiting NPC does not inherit the fixed merchant's shop");
    gQuestNpcTeleport.Run(roaming);
    Require(gObj[roaming].X!=13 || gObj[roaming].Y!=22,"unbound Marlon uses his original teleport route");

    SetBinding(L"Shop29",L"Map",L"2");
    SetBinding(L"Shop31",L"Map",L"0");
    ShopDataLoad();
    ShopVisit(user,dealer,31,ITEMGET(14,1),1);
    ShopVisit(user,deviasDealer,29,ITEMGET(14,0),3);
    SetBinding(L"Shop31",L"Map",L"2");
    ShopDataLoad();
    Require(StudioShopAt(229,2,13,22)==29 && !StudioShopAvailable(31) && StudioShopAt(229,0,13,22)==-1,
        "duplicate location publishes the lower slot only and releases the previous location");
    SetBinding(L"Shop31",L"Map",L"0");
    SetBinding(L"Shop29",L"Map",L"0oops");
    ShopDataLoad();
    Require(StudioShopAt(229,2,13,22)==29 && StudioShopAt(229,0,13,22)==31,
        "invalid edit keeps the previous binding while corrected duplicate recovers");
    SetBinding(L"Shop29",L"Map",L"2");
    WriteWide(shopFile,"15 511 0 0 0 0 0 0\n");
    ShopDataLoad();
    ShopVisit(user,deviasDealer,29,ITEMGET(14,0),3);
    std::string tooMany;
    for(int i=0;i<=MAX_ITEM_IN_SHOP;++i)tooMany+="14 0 3 0 0 0 0 0\n";
    WriteWide(shopFile,tooMany.c_str());
    ShopDataLoad();
    ShopVisit(user,deviasDealer,29,ITEMGET(14,0),3);

    Talk(user,deviasDealer);
    Buy(user);
    Require(inventory[INVENTORY_BAG_START].m_Type==ITEMGET(14,0),"player is holding an item before the reload");
    int holdingBalance=gObj[user].Money;
    WriteWide(shopFile,"14 4 1 0 0 0 0 0\n");ShopDataLoad();
    Sell(user,INVENTORY_BAG_START);
    Require(inventory[INVENTORY_BAG_START].m_Type==ITEMGET(14,0) && gObj[user].Money==holdingBalance,"stale shelf cannot sell the held item");
    CGCloseWindow(user);
    Talk(user,deviasDealer);
    Sell(user,INVENTORY_BAG_START);
    Require(!inventory[INVENTORY_BAG_START].IsItem(),"reopened merchant accepts the held item");
    int emptyBalance=gObj[user].Money;
    WriteWide(shopFile,"14 4 2 0 0 0 0 0\n");ShopDataLoad();
    Buy(user);
    Require(!inventory[INVENTORY_BAG_START].IsItem() && gObj[user].Money==emptyBalance,"stale shelf cannot purchase the replacement item");
    CGCloseWindow(user);
    ShopVisit(user,deviasDealer,29,ITEMGET(14,4),2);
    SetBinding(L"Shop29",L"File",NULL);
    ShopDataLoad();
    Require(!StudioShopAvailable(29) && StudioShopAt(229,2,13,22)==-1,"removed merchant relinquishes its location");
    gQuestNpcTeleport.Run(deviasDealer);
    Require(gObj[deviasDealer].X!=13 || gObj[deviasDealer].Y!=22,"removing a binding restores the roaming service");

    CItemBagEx bag;bool maps=false;CItem picked;int idx=-1;
    Require(bag.ReadStudioBag(bagFile,maps)&&maps&&bag.PickItem(picked,idx)&&idx==0,"native extended drop parser");
    Require(picked.m_Type==ITEMGET(14,0)&&picked.m_Level==3,"native item roll");
    LoadStudioBags();
    MapClass& map=MapC[0];map.m_ItemCount=0;map.m_cItem[0].Clear();
    gObj[mob].m_Index=mob;gObj[mob].Type=OBJ_MONSTER;gObj[mob].Class=0;gObj[mob].m_RecallMon=-1;
    gObj[mob].X=13;gObj[mob].Y=22;gObj[mob].Level=4;
    StudioMonsterDrops(&gObj[mob],&gObj[user]);Require(map.m_ItemCount==0,"map's minimum monster level");
    gObj[mob].Level=5;StudioMonsterDrops(&gObj[mob],&gObj[user]);
    Require(map.m_ItemCount==1&&map.m_cItem[0].m_SellMoney==1234,"monster reward reaches game map");
    WritePrivateProfileStringA("EventBag84","Chance","0",".\\StudioBindings.ini");LoadStudioBags();StudioMonsterDrops(&gObj[mob],&gObj[user]);
    Require(map.m_ItemCount==1,"zero chance takes effect on next kill");
    puts("PASS real GS objects: fixed spawns on two maps, stock packets, buying and selling, original vendors, roaming NPCs, live binding swaps, duplicates, invalid stock, stale windows, removal, Unicode stock and monster rewards");fflush(stdout);
    if(GetFileAttributesA("deployed.ini")!=INVALID_FILE_ATTRIBUTES)CheckLocal450(user);
    fflush(stdout);
    ExitProcess(0);
}
