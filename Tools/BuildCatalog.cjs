// Regenerate the offline catalogue from this workspace's audited build and game scripts.
const fs=require('fs'),path=require('path');
const repo=path.resolve(__dirname,'..'), workspace=path.dirname(repo), sc=path.join(workspace,'TTBuild/work/gs/Source');
const data=JSON.parse(fs.readFileSync(path.join(workspace,'TTBuild/work/server-config-audit/loadfiles/gameserver-manifest.json'),'utf8'));
const names='服务器规则|物品定义|技能定义|基础任务|校验表|移动指令|本地参数|基础消息|服务器标识|地图服务器路由|怪物与 NPC 刷新|怪物属性|传送门|恶魔广场|血色城堡|混沌城堡|坎特鲁|白法师入侵|活动时间表|城堡深渊|攻城周期与 NPC|狼魂要塞|地图等级与区域|坎特鲁刷怪|怪物技能元素|怪物技能单元|怪物技能分配|怪物 AI 元素|怪物 AI 状态机|怪物 AI 单元|怪物 AI 规则|怪物 AI 组|再生宝石选项|再生宝石精炼|380 物品效果|物品附加效果|套装方案|套装部件|会员名单|长矛命中区域|电火花命中区域|技能附加参数|怪物 AI 移动路径|通信解密资源|通信加密资源|认证表|认证索引|旧商城物品|旧商城选项|混沌卡片抽奖'.split('|');
const labels={SCF_Common:'全局规则与地形映射',SCF_Character:'角色成长与职业',SCF_Reset:'普通转生',SCF_ResetMasters:'大师转生',
SCF_Connect:'实例连接与文件映射',SCF_SpawnMonsters:'额外刷怪',SCF_ChaosMachine:'合成规则',SCF_ItemDropRate:'物品掉落率',
SCF_Items:'物品参数',SCF_Warehouse:'仓库',SCF_Quest:'系列任务',SCF_CustomQuests:'自定义任务索引',SCF_ExtraExp:'经验倍率',
SCF_Marry:'结婚',SCF_Commands:'角色指令',SCF_GMSystem:'GM 权限',SCF_News:'公告',SCF_SkillTreeData:'大师技能树',
SCF_Skills:'技能公式',SCF_SkillsAutoLearn:'技能自动学习',SCF_Ranking:'排名参数',SCF_GensPvP:'家族 PvP',
SCF_PvPSystem:'地图与 PK 规则',SCF_CrystalWall:'CrystalWall',SCF_BlackList:'访问黑名单',SCF_CashShop:'商城设置',
SCF_CashShop_Category:'商城分类',SCF_CashShop_Package:'商城礼包',SCF_CashShop_Product:'商城商品'};
const rows=data.rows.map(r=>{
 const n=r.key.startsWith('Data')?Number(r.key.slice(4)):-1;
 const id=n>=0?r.key:r.key==='Quest001'?'Quest001':r.path.replaceAll('\\','/');
 let kind=r.type==='INI'?'ini':r.type.includes('命中')?'hit':r.type.includes('二进制')?'binary':r.type.includes('字典')?'message':'table';
 const stem=path.parse(r.path).name;
 let group=n>=0?(n<10?'基础与角色':n<=12?'地图与怪物':n<=21?'活动与攻城':n<=31?'地图与怪物':n<=41?'物品与技能':'系统资源'):
   r.path.includes('/WzShop/')?'商城':r.path.includes('/SCFBots/')?'Bot 与 NPC':r.path.includes('/Event')?'活动与攻城':
   /Items\/|Skills\/|PointsShops\/|CrystalEdition\//.test(r.path)?'物品与技能':/Quest|Message/.test(r.path)?'任务与消息':'规则与角色';
 let name=n>=0?names[n]:(labels[stem]||stem.replace(/^SCF_/,''));
 if(n===47||n===48)group='商城';
 if(r.path.includes('/WzShop/'))kind='cash';
 let cmd=r.entry.includes('IP Load')?0:r.entry.includes('CrystalWall')?32827:r.entry.includes('CashShop')?32828:
    r.entry.startsWith('Map Server')?32820:r.entry.startsWith('Castle')?32819:r.entry.startsWith('Shop')?32775:r.entry.startsWith('Monster')?32772:32790;
 if(n===13)cmd=32795; if(n===14)cmd=32796;if(n===15)cmd=32818;if(n===17)cmd=32800;if(n===18||n===19)cmd=32794;
 return [id,r.path,group,name,kind,r.edition==='普通服'?'N':r.edition==='攻城服'?'C':'NC',cmd,r.condition];
});
const extra=(id,p,g,n,k,edition,cmd,detail='')=>rows.push([id,p,g,n,k,edition,cmd,detail]);
const bundle='SCFData/PointsShops/WzShop/SCF_CashShop_Bundle.txt';
extra(bundle,bundle,'商城','礼包购买与赠送内容','cash','NC',32790,'新版 GS 可按礼包覆盖实际发放的商品规格，随商城一同重载。');
extra('CloseList','GameServer/closeplayer.txt','规则与角色','手动下线名单','table','NC',0,'由 GS 原生 Close Player 操作读取，保存名单不会触发下线。');
extra('CSList','Data/SCF_ServerList.cfg','连接服务','服务器列表','table','T',111);
extra('CSBlock','Data/SCF_BlackList.dat','连接服务','连接黑名单','table','T',112);
extra('CSConfig','Data/SCF_Config.ini','连接服务','更新、版本与监听','ini','T',113);
extra('LinkConfig','Config.ini','连接与数据库','Link 服务参数','ini','L',0,'服务角色启动时读取；MySQL 段在新连接或重连时读取。');
extra('LinkAllow','Data/TT_AllowedList.dat','连接与数据库','来访许可名单','table','L',0,'启动时读取');
fs.writeFileSync(path.join(repo,'Catalog/Files.tsv'),rows.map(r=>r.map(s=>String(s||'').replace(/[\r\n\t]/g,' ')).join('\t').trimEnd()).join('\n')+'\n');
// Explicit key reads for commonserver.cfg; individual menu IDs are narrower than Option Reload.
const strip=s=>s.replace(/\/\*[\s\S]*?\*\//g,m=>m.replace(/[^\n]/g,' ')).replace(/\/\/[^\r\n]*/g,'');
const gs=strip(fs.readFileSync(path.join(sc,'GameMain.cpp'),'latin1')).split('\n');
const events={1:32795,2:32796,4:32799,5:32800,6:32802,7:32803,10:32805,13:32818,15:32825,16:32826};
const etc={1:32809,2:32810,3:32811,4:32815,5:32812,7:32814,8:32816,9:32817};
let keys=new Map(),part=0,sub=0;
function gather(lines,command){
 for(const line of lines){
  if(!line.includes('ConnDataFiles[0]'))continue;
  let m=line.match(/GetPrivateProfile(?:Int|String)\s*\(\s*"GameServerInfo"\s*,\s*"([^"]+)"/i);
  if(m && (!keys.has(m[1])||command!==32790))keys.set(m[1],command);
 }
}
for(let i=0;i<gs.length;i++){
 let line=gs[i];
 if(line.startsWith('void ReadEventInfo(')){part=1;sub=0;}
 if(line.startsWith('void ReadGameEtcInfo(')){part=2;sub=0;}
 const m=line.match(/^\s*case\s+(\d+)\s*:/);if(m)sub=+m[1];
 if(i+1>=1540 && i+1<=1956 || part)gather([line],part===1?(events[sub]||32790):part===2?(etc[sub]||32790):32790);
}
gather(strip(fs.readFileSync(path.join(sc,'BloodCastle.cpp'),'latin1')).split('\n').filter(s=>s.includes('GetPrivateProfile')),32796);
keys.delete('StalkProtocol'); // DSGN_COMPILE=0
fs.writeFileSync(path.join(repo,'Catalog/CommonKeys.tsv'),[...keys].map(r=>r.join('\t')).join('\n')+'\n');
