// Compiled against the same objects as the normal and castle GameServers.
#include "stdafx.h"
#include "GameMain.h"
#include "LogProc.h"
#include "user.h"
#include "ObjBotAlchemist.h"
#include "ObjBotBuffer.h"
#include "ObjBotPet.h"
#include "ObjBotRacer.h"
#include "ObjBotReward.h"
#include "ObjBotStore.h"
#include "ObjBotTrader.h"
#include "ObjBotWarper.h"
#include "ObjBotVipShop.h"
#include "SCFVipShop.h"
// Inspect the live reader's active pool and slots without starting an event or creating a drop.
#define private public
#include "SCFBotHidenSeek.h"
#undef private
#include <fstream>

static void require(bool success,const char *name) {
    if(!success) {fprintf(stderr,"Failed: %s\n",name);fflush(stderr);ExitProcess(1);}
}
static LRESULT CALLBACK rejectDialog(int action,WPARAM wp,LPARAM lp) {
    if(action==HCBT_ACTIVATE) {
        char type[64]={};
        GetClassNameA((HWND)wp,type,sizeof(type));
        require(strcmp(type,"#32770")!=0,"GS configuration reader opened an error dialog");
    }
    return CallNextHookEx(NULL,action,wp,lp);
}
static void hiderReload() {
    const char *path="..\\SCFData\\SCFBots\\SCF_BotHideAndSeek.txt";
    const char *backup="HiderReloadOriginal.txt";
    require(CopyFileA(path,backup,FALSE)!=0,"back up the isolated studio fixture");
    {
        std::ofstream script(path);
        script<<"1\n50 \"Hider\"\nend\n2\n2 7 4 5 0\n3 8 8 6 2\nend\n"
              <<"3\n2 10 10 20 20 \"First\"\n2 30 30 40 40 \"Second\"\nend\n"
              <<"4\n14 13 0 0 0 0 0 0 0\n14 14 0 0 0 0 0 0 0\nend\n";
        script.close();require(script.good(),"first hide-and-seek fixture");
    }
    BotHider.Init(".\\test.ini");
    require(BotHider.ItemCount==2 && BotHider.reward[1].num==ITEMGET(14,14),"first reward pool replaces the previous load");
    require(BotHider.posCount==2 && BotHider.bot.body[2].Enabled && BotHider.bot.body[3].Enabled,"first positions and equipment");
    {
        std::ofstream script(path);
        script<<"1\n50 \"Hider\"\nend\n2\n3 8 15 9 3\nend\n3\n3 40 40 50 50 \"New location\"\nend\n"
              <<"4\n12 15 3 2 1 0 20 0 0\nend\n";
        script.close();require(script.good(),"replacement hide-and-seek fixture");
    }
    for(int i=0;i<2;i++) {
        BotHider.Init(".\\test.ini");
        require(BotHider.ItemCount==1 && BotHider.reward[0].num==ITEMGET(12,15) && BotHider.reward[0].Level==3,"deleted rewards are no longer eligible");
        require(BotHider.posCount==1 && strcmp(BotHider.GetBotLocName(0),"New location")==0,"removed hide-and-seek location");
        require(!BotHider.bot.body[2].Enabled && BotHider.bot.body[3].Enabled && BotHider.bot.body[3].num==ITEMGET(8,15),"removed equipment slot and replacement appearance");
    }
    require(CopyFileA(backup,path,FALSE)!=0,"restore the isolated studio fixture for the next edition");
}
int main() {
    SetErrorMode(SEM_NOGPFAULTERRORBOX|SEM_FAILCRITICALERRORS);
    SetWindowsHookExA(WH_CBT,rejectDialog,NULL,GetCurrentThreadId());
    LogInit(0);
    const char *ini=".\\test.ini";
    WritePrivateProfileStringA("Common","SCFHideAndSeekEnabled","1",ini);
    WritePrivateProfileStringA("Common","SCFVipShopEnabled","1",ini);
    BotHider.Init(".\\test.ini");
    require(*BotHider.GetBotName() && *BotHider.GetBotLocName(0),"hide-and-seek bot and location");
    hiderReload();
    BotAlchemist.Read("..\\SCFData\\SCFBots\\SCF_BotAlchemist.txt");
    BotBuff.Read("..\\SCFData\\SCFBots\\SCF_BotBuffer.txt");
    require(BotBuff.bot[0].SkillCount>0,"buffer skills");
    botPet.Read("..\\SCFData\\SCFBots\\SCF_BotPet.txt");
    BotReward.Read("..\\SCFData\\SCFBots\\SCF_BotReward.txt");
    require(BotReward.bot.body[2].Enabled,"reward bot equipment");
    BotStore.Read("..\\SCFData\\SCFBots\\SCF_BotStore.txt");
    require(BotStore.bot[0].ItemCount>0,"store inventory");
    BotTrader.Read("..\\SCFData\\SCFBots\\SCF_BotTrader.txt");
    BotWarper.Read("..\\SCFData\\SCFBots\\SCF_BotWarper.txt");
    require(BotWarper.bot[0].Warp_X!=0,"warp destination");
    BotVipShop.Read("..\\SCFData\\CrystalEdition\\BotVipShop\\SCF_BotVipShop.txt");
    require(BotVipShop.bot[0].body[2].Enabled,"VIP shop equipment");
    SVShop.Init(".\\test.ini","..\\SCFData\\CrystalEdition\\BotVipShop\\SCF_VipShop.txt");
    require(SVShop.item[0].Price_1Day>0,"VIP period prices");

    BotRacer.Read("..\\SCFData\\SCFBots\\SCF_BotRacer.txt");
    require(strcmp(BotRacer.bot[0].Name,"[Studio]01")==0 && BotRacer.bot[1].Enabled,"race bot definitions");
    require(BotRacer.bot[0].body[2].num==ITEMGET(7,35),"edited equipment");
    bool found=false;
    for(int i=0;i<MAX_BOTRACERMAXPOS;i++) {
        const botRacerPosition &start=BotRacer.bot[0].Pos[i],&checkpoint=BotRacer.bot[1].Pos[i];
        if(strcmp(start.Text,"Meet at // start")!=0)continue;
        require(start.Map==1 && start.X==22 && start.Y==33,"added start coordinates");
        require(strcmp(checkpoint.Text,"Checkpoint!")==0 && checkpoint.Map==4 && checkpoint.X==44 && checkpoint.Y==55,"added checkpoint");
        found=true;break;
    }
    require(found,"added route");
    require(BotRacer.RewardCount>=2,"added rank");
    const botReward_Data_Struct &reward=BotRacer.reward[BotRacer.RewardCount-1];
    require(reward.Zen==54321 && reward.num==ITEMGET(14,13) && reward.Sock5==7 && reward.JOH==8 && reward.Days==0 && reward.IsForeverFFFE==1,"added ranked reward");
    puts("All 11 production readers loaded the studio output. BotRacer fields and repeated hide-and-seek reloads with removed rewards, positions and equipment passed.");
    fflush(stdout);ExitProcess(0);
}
