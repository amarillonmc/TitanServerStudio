#include <winsock2.h>
#include <windows.h>
#include <cassert>
#include <cstdio>
#include <vector>
#include "CashBundle.h"

struct MuItemShop_ProductID { int ID1,ID2,ItemID; };
struct Pack { int Value,PackID,ItemID,Option; };
struct Player {char Name[16],AccountID[16];int CShopInfoModified_Points;};
Player gObj[2]={{"Buyer","A",0},{"Recipient","B",0}};
struct Shop {
    Pack PackID[1];MuItemShop_ProductID ProdID[512];int ProductCount,balance,spaces,charged,finished;
    int owner,list;
    int GetPack_Index(int id,int opt,int item){return id==PackID[0].PackID&&opt==PackID[0].Option&&item==PackID[0].ItemID?0:-1;}
    bool HaveSpace(int who,int type,int count){owner=who;list=type;return spaces>=count;}
    bool RemovePointsbyPackage(int who,BYTE wallet,WORD index){
        assert(who==0&&wallet==252&&index==0);if(balance<PackID[index].Value)return false;
        ++charged;balance-=PackID[index].Value;return true;
    }
    void SendPoints(int who){assert(who==0);++finished;}
} MuItemShop;
struct Socket {SOCKET sock;SOCKET GetSocket(){return sock;}} wsExServerCli;
struct Log{void Output(const char*, ...) {}} WZ_ITEMSHOP_LOG;
int response,received,legacy;std::vector<int> delivery;
void DataSend(int who,BYTE* data,int n){assert(who==0&&n==9);response=data[3];++received;}
void MuItemShopBuySend(int who,WORD product,BYTE wallet){assert(who==0&&wallet==252);delivery.push_back(product);}
void MuItemShopGiftBuySend(int who,WORD product,BYTE wallet,char* name,char* message){
    assert(who==1&&wallet==252&&strcmp(name,"Buyer")==0&&strcmp(message,"gift")==0);delivery.push_back(product);
}
// Generated from the actual MuItemShop.cpp adapter by CashBundleVerify.ps1.
#include "CashAdapter.inc"

void Reset(){
    MuItemShop.balance=12;MuItemShop.spaces=3;MuItemShop.charged=0;MuItemShop.finished=0;
    MuItemShop.PackID[0].Value=12;wsExServerCli.sock=1;delivery.clear();received=0;response=0;legacy=0;
}
void Call(int recipient,BYTE wallet=252,int option=0)
{
    char message[]="gift";
    if(HandledBundle(0,recipient,77,option,500,wallet,recipient?message:NULL))return;
    ++legacy;
}
void NoSale(){
    assert(MuItemShop.charged==0 && delivery.empty() && !received && !legacy && !MuItemShop.finished);
}
void Write(const char* text){std::ofstream file("bundle.txt");file<<text;}
int Generated(std::string folder,int id){
    int line;assert(CashBundle::Load(bundleRules,(folder+"/SCF_CashShop_Bundle.txt").c_str(),line));
    assert(bundleRules.packages.count(id)==1);
    std::ifstream offers((folder+"/SCF_CashShop_Package.txt").c_str());
    std::string row;bool found=false;
    while(std::getline(offers,row)){
        std::istringstream fields(row);int cat,sort,number,group,item,price,opt;
        if(fields>>cat>>sort>>number>>group>>item>>price>>opt && number==id){
            MuItemShop.PackID[0]={price,number,item,opt};found=true;break;
        }
    }
    assert(found && MuItemShop.PackID[0].Value==12);
    std::ifstream products((folder+"/SCF_CashShop_Product.txt").c_str());MuItemShop.ProductCount=0;
    while(std::getline(products,row)){
        std::istringstream fields(row);int group,opt,price,item;
        if(fields>>group>>opt>>price>>item){assert(MuItemShop.ProductCount<512);MuItemShop.ProdID[MuItemShop.ProductCount++]={group,opt,item};}
    }
    const CashBundle::Recipe& recipe=bundleRules.packages[id];assert(recipe.products.size()==3);
    for(int gift=0;gift<=1;++gift){
        Reset();char message[]="gift";
        assert(HandledBundle(0,gift,id,MuItemShop.PackID[0].Option,MuItemShop.PackID[0].ItemID,(BYTE)recipe.wallet,gift?message:NULL));
        assert(MuItemShop.charged==1 && delivery.size()==3 && !MuItemShop.balance);
        for(size_t i=0;i<delivery.size();++i){
            const MuItemShop_ProductID& p=MuItemShop.ProdID[delivery[i]];
            assert(p.ID1==recipe.products[i].group && p.ID2==recipe.products[i].variant && p.ItemID==recipe.products[i].item);
        }
    }
    puts("Verified direct purchase and gift using all three server tables written by the WinForms bundle selector.");return 0;
}
int main(int argc,char** argv)
{
    if(argc==3)return Generated(argv[1],atoi(argv[2]));
    int line;
    assert(CashBundle::Load(bundleRules,"missing.txt",line));Reset();Call(0);assert(legacy==1);
    Write("");assert(CashBundle::Load(bundleRules,"bundle.txt",line));Reset();Call(0);assert(legacy==1);
    MuItemShop.ProductCount=3;MuItemShop.PackID[0].PackID=77;MuItemShop.PackID[0].ItemID=500;MuItemShop.PackID[0].Option=0;
    MuItemShop.ProdID[0]={1,10,100};MuItemShop.ProdID[1]={2,11,101};MuItemShop.ProdID[2]={1,0,100};
    Write("77 252 3 1 10 100 2 11 101 1 10 100\n");
    assert(CashBundle::Load(bundleRules,"bundle.txt",line));
    for(int gift=0;gift<=1;++gift){
        Reset();Call(gift);assert(!legacy && MuItemShop.charged==1 && MuItemShop.balance==0 && received==1 && MuItemShop.finished==1);
        assert(MuItemShop.owner==gift && MuItemShop.list==(gift?0x47:0x53) && response==(gift?4:3));
        assert(delivery.size()==3 && delivery[0]==0 && delivery[1]==1 && delivery[2]==0);
        Reset();MuItemShop.spaces=2;Call(gift);NoSale();
        Reset();MuItemShop.balance=11;Call(gift);NoSale();
        Reset();Call(gift,253);NoSale();
        Reset();Call(gift,252,99);NoSale();
        Reset();wsExServerCli.sock=INVALID_SOCKET;Call(gift);NoSale();
        Reset();MuItemShop.PackID[0].Value=-1;Call(gift);NoSale();
    }
    Write("77 252 1 1 0 100\n");assert(CashBundle::Load(bundleRules,"bundle.txt",line));
    Reset();Call(0);assert(delivery.size()==1 && delivery[0]==2);
    Write("77 252 2 1 10 100 1 90 100\n");assert(CashBundle::Load(bundleRules,"bundle.txt",line));
    Reset();Call(0);NoSale();
    Write("77 252 0\n");assert(CashBundle::Load(bundleRules,"bundle.txt",line));Reset();Call(0);NoSale();Call(1);NoSale();
    Write("77 252 0\n77 252 0\n");assert(!CashBundle::Load(bundleRules,"bundle.txt",line)&&line==2);Reset();Call(0);NoSale();
    Write("77 252 46\n");assert(!CashBundle::Load(bundleRules,"bundle.txt",line));
    Write("78 253 0 // other package\n");assert(CashBundle::Load(bundleRules,"bundle.txt",line));Reset();Call(0);assert(legacy==1);
    puts("Verified production purchase and gift delivery adapter, wallets, exact variants, ordered repeated rewards, capacity, single debit, rejection, missing/empty/invalid reloads and unchanged legacy routing.");
}
