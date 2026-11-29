// Build the INI field dictionary from the source trees used by TTBuild.
// The shipped INIs may contain unused keys or omit supported ones.
const fs = require('fs');
const path = require('path');
const repo = path.resolve(__dirname, '..'), root = path.dirname(repo);
const gs = path.join(root, 'TTBuild/work/gs/Source');
const cs = path.join(root, 'TTBuild/work/cs/src');
const link = path.join(root, 'TitanLinkServer/SCFDS/Source');
const catalog = path.join(repo, 'Catalog');
const files = fs.readFileSync(path.join(catalog, 'Files.tsv'), 'utf8').trimEnd().split(/\r?\n/)
    .map(row => row.split('\t')).filter(row => row[4] === 'ini' || (row[4] === 'cash' && /\.ini$/i.test(row[1])));
const byName = new Map(files.map(row => [path.posix.basename(row[1]).toLowerCase(), row[0]]));
const byId = new Map(files.map(row => [row[0], row]));
const result = new Map();

// The FilePath parameters below are bound by CReadConfig::Init, GameMain,
// the corresponding subsystem's Init function, or the GS reload handler.
const readers = {
    'AntiAFKClass::Init':'AntiAFK', 'AutoExpClass::Init':'Common', 'cBlueEvent::Init':'BlueEvent',
    'cBossAttack::Init':'BossAttack', 'CCashShop::LoadShopOption':'Data48',
    'CCastleSiege::LoadPreFixData':'Data00', 'cCrystalWall::Read':'CrystalWall', 'cCQuest::Init':'CustomQuests',
    'CDoppelGanger::Init':'Doppelganger', 'cGensCloseMap::Init':'GensPvP', 'GensPvP::LoadCfg':'GensPvP',
    'CGMMng::Init':'Commands', 'cGreenEvent::Init':'GreenEvent', 'cHalloweenEvent::Init':'HalloweenEvent',
    'cHappyHour::Init':'HappyHourEvent', 'cHitAndUp::Init':'HitAndUpEvent', 'CIllusionTemple::Init':'IllusionTemple',
    'cImperialGuardian::ReadConfigs':'ImperialGuardian', 'MarrySystem::Init':'Marry', 'cMossShop::Init':'MossMerchant',
    'cMuItemShop::Init':'CashShop', 'NewsClass::Init':'News', 'ObjBotPet::ReadCfg':'BotConfigs',
    'ObjBotRacer::Init':'Racer', 'cCherryBlossom::Read':'CherryBlossom', 'cLuckyPenny::Read':'LuckyPenny',
    'CPCShop::LoadShopIni':'PCPoint', 'RaklionClass::ReadINI':'RaklionEvent', 'ObjBotHider::Init':'HideAndSeekEvent',
    'PvPSystem::Read':'PvPSystem', 'SCFVipShop::Init':'VipShop', 'CSkillAdditionInfo::Load':'Data41',
    'cSkyEvent::ReadINI':'SkyEvent', 'cSummerEvent::Init':'SummerEvent', 'cSwampEvent::ReadConfigs':'SwampEvent',
    'cVipSystem::Init':'VIP', 'cXMasEvent::Init':'XMasEvent', 'cResetSystem::Init':['Reset','ResetMasters']
};
for (const name of ['SocketOptions','Warehouse','ExtraExp','Connect','Commands','Items','ChaosMachine','Common','Character','Skill','ReadConnections'])
    readers['CReadConfig::'+name] = name === 'Skill' ? 'Skills' : name === 'ReadConnections' ? 'Connect' : name;

function trimComments(text) {
    return text.replace(/"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\/\/[^\n]*|\/\*[\s\S]*?\*\//g,
        match => match.startsWith('/') ? match.replace(/[^\n]/g,' ') : match);
}
function fileId(name) {
    const id = byId.has(name) ? name : byName.get(('SCF_'+name+'.ini').toLowerCase());
    if (!id) throw new Error('Unknown catalog file '+name);
    return id;
}
function destinations(c) {
    if (c.service === 'T') return ['CSConfig'];
    if (c.service === 'L') return ['LinkConfig'];
    if (c.fn === 'CReadConfig::Ranking') return []; // No call site in either shipped edition.
    const arg = c.args.at(-1), slot = arg.match(/ConnDataFiles\[(\d+)\]/);
    if (slot) return ['Data'+slot[1].padStart(2,'0')];
    if (arg === 'RANKINGINI') return [fileId('Ranking')];
    if (arg === 'BLISTCFGFILE') return [fileId('BlackList')];
    if (/SCF_Common\.ini"/i.test(arg)) return [fileId('Common')];
    const target = readers[c.fn];
    if (!target) throw new Error('Unmapped reader '+c.file+':'+c.line+' '+c.fn+' '+arg);
    return [].concat(target).map(fileId);
}
function numericDefine(file, name) {
    const source = fs.readFileSync(path.join(gs,file),'latin1');
    const m = source.match(new RegExp('^\\s*#define\\s+'+name+'\\s+(\\d+)\\b','m'));
    if (!m) throw new Error('Missing '+name+' in '+file);
    return Number(m[1]);
}
const features = {};
for (const name of ['DSGN_COMPILE','WL_PROTECT','PACK_EDITION','IsS6E2_And_EngProtocol_Enabled','CRYSTAL_EDITION'])
    features[name] = numericDefine('Compile.h',name);
features.DSGN_RESET_SYSTEM = features.DSGN_COMPILE ? 1 : 0; // DSGN.h
function enabled(guard, castle) {
    const expr = guard.expr.replace(/[()\s]/g,'');
    const m = expr.match(/^(\w+)(==|>=|<=|!=|>|<)(\d+)$/);
    if (!m) throw new Error('Unreviewed build guard '+guard.expr);
    const value = m[1] === 'GS_CASTLE' ? Number(castle) : features[m[1]];
    if (value === undefined) throw new Error('Unreviewed build option '+m[1]);
    const rhs = Number(m[3]);
    const yes = {'==':value===rhs, '>=':value>=rhs, '<=':value<=rhs, '!=':value!==rhs, '>':value>rhs, '<':value<rhs}[m[2]];
    return guard.negative ? !yes : yes;
}
function splitArgs(text) {
    let args = [], arg = '', depth = 0, quoted = false;
    for (let i=0;i<text.length;i++) {
        const ch=text[i];
        if (quoted && ch==='\\') { arg+=ch+text[++i];continue; }
        if (ch==='"') quoted=!quoted;
        if (!quoted) {
            if (ch==='(') depth++;
            if (ch===')' && !depth) { args.push(arg.trim());return args; }
            if (ch===')') depth--;
            if (ch===',' && !depth) { args.push(arg.trim());arg='';continue; }
        }
        arg+=ch;
    }
    throw new Error('Unterminated Win32 profile read: '+text.slice(0,32));
}
function literal(s) {
    if (!/^"(?:\\.|[^"\\])*"$/.test(s)) throw new Error('Expected C string literal: '+s);
    return s.slice(1,-1).replace(/\\(\\|"|0)/g,(_,c)=>c==='0'?'':c);
}
function sequence(start,count,format) { return Array.from({length:count},(_,i)=>format(start+i)); }
const mapKeys = sequence(0,numericDefine('ReadConfig.h','MAX_MAP_NUMBER'),i=>'Map'+String(i).padStart(2,'0'));
const skyStages = sequence(1,numericDefine('SkyEvent.h','MAX_SKY_EVENT_STAGES'),i=>i);
const skyLevels = sequence(1,numericDefine('SkyEvent.h','MAX_SKY_EVENT_LEVEL'),i=>'Level '+i);
const linkRoles = {'cDataServer::Initialize':['DataServer1','DataServer2'],'cPostServer::Initialize':['PostServer'],
    'cWzExDBServer::Initialize':['WzExDB'],'cJoinServer::Initialize':['JoinServer'],'cExtraServer::Initialize':['ExtraServer']};
function expand(c) {
    const [section,key,raw] = c.args;
    let sections,keys,remark='',fallback=raw;
    if (section.startsWith('"')) sections=[literal(section)];
    else if (c.service==='L' && section==='sName') sections=linkRoles[c.fn];
    else if (c.file==='SkyEvent.cpp' && section==='sBuf') sections=skyLevels;
    if (!sections) throw new Error('Dynamic section in '+c.file+':'+c.line);
    if (key.startsWith('"')) keys=[literal(key)];
    else if (key==='news_line') keys=sequence(0,100,i=>'SCF_News_'+String(i).padStart(2,'0')); // min(33,sections)*3 + 1
    else if (key==='Day') keys=sequence(0,7,i=>'SCFDay_'+String(i).padStart(2,'0'));
    else if (key==='sBuf2') keys=skyStages.map(i=>'SCFSkyEventExtraExpStage'+i);
    else if (key==='sBuf3') keys=skyStages.map(i=>'SCFSkyEventMinutesStage'+i);
    else if (key==='etiqueta' && c.file==='CustomQuest.cpp')
        keys=sequence(1,numericDefine('CustomQuest.h','CQMAXCOUNT'),i=>'Quest'+String(i).padStart(3,'0'));
    else if (key==='etiqueta' && c.fn==='CReadConfig::Connect') {
        // The three calls share a key buffer. The destination array identifies the loop.
        const table = c.args[3].match(/^(ConnDataFiles|ConnShopDataFiles|ConnEventDropDataFiles)\[i\]$/);
        if (!table) throw new Error('Unknown path binding '+c.args[3]);
        const [prefix,count] = {ConnDataFiles:['Data',50],ConnShopDataFiles:['Shop',29],ConnEventDropDataFiles:['EventBag',84]}[table[1]];
        keys=sequence(0,count,i=>prefix+String(i).padStart(2,'0'));
    }
    else if (key==='etiqueta' && ['Terrains','GensCloseMap','SCFHalloweenInMaps','TraceMinLevel','SocketDropRate',
                    'MapsExtraExpSingle','MapsExtraExpParty','MapsPvP'].includes(sections[0])) keys=mapKeys;
    if (!keys) throw new Error('Unknown dynamic INI key in '+c.file+':'+c.line);
    if (raw==='ReadConfig.Max_Normal_Level') {fallback='400';remark='默认跟随 SCF_Character.ini / Common / SCFMaxNormalLevel';}
    return sections.flatMap(sec=>keys.map((keyName,i)=>{
        let d=fallback;
        if (raw==='(10*(iStage+1))') d=String(10*(i+1));
        if (d.startsWith('"')) d=literal(d);
        else if (!/^-?(?:0x[\dA-Fa-f]+|\d+(?:\.\d+)?)$/.test(d)) throw new Error('Unknown default '+d);
        return [sec,keyName,d,remark];
    }));
}
function add(c) {
    for (const id of destinations(c)) {
        let roles=byId.get(id)[5];
        if (c.service==='GS') {
            roles=[...roles].filter(r=>c.guards.every(g=>enabled(g,r==='C'))).join('');
            if (c.fn==='CCastleSiege::LoadPreFixData') roles=roles.replace('N','');
        }
        if (!roles) continue;
        for (const [section,key,def,note] of expand(c)) {
            const idx=[id,section,key].join('\t').toLowerCase();
            const evidence=(c.service==='L'?'TitanLinkServer/':c.service==='T'?'TitanCS/':'')+c.file+':'+c.line;
            const previous=result.get(idx);
            if (!previous) result.set(idx,[id,section,key,c.type,def,evidence,roles,note]);
            else {
                previous[6]=[...'NCTL'].filter(r=>(previous[6]+roles).includes(r)).join('');
                if (previous[4]!==def) previous[7]='读取入口有不同的缺省值，另见 '+evidence+'（'+def+'）';
            }
        }
    }
}
function scan(dir,service) {
    for (const file of fs.readdirSync(dir).filter(f=>f.endsWith('.cpp')).sort()) {
        const lines=trimComments(fs.readFileSync(path.join(dir,file),'latin1')).split(/\r?\n/);
        let fn='';
        const guards=[];
        for (let i=0;i<lines.length;i++) {
            const l=lines[i], directive=l.match(/^\s*#\s*(if|ifdef|ifndef|else|elif|endif)\b(.*)/);
            if (directive) {
                if (directive[1]==='endif') guards.pop();
                else if (directive[1]==='else') guards[guards.length-1].negative=true;
                else if (directive[1]==='elif') guards[guards.length-1]={expr:directive[2],negative:false};
                else guards.push({expr:directive[2],negative:directive[1]==='ifndef'});
            }
            const signature=l.match(/^(?:[\w*&]+\s+)+([\w:]+)\s*\([^;]*$/);
            if (signature) fn=signature[1];
            for(const match of l.matchAll(/\bGetPrivateProfile(Int|String)(?:A)?\s*\(/g)) {
                const rest = l.slice(match.index+match[0].length);
                const args=splitArgs(rest+'\n'+lines.slice(i+1,i+12).join('\n'));
                let type=match[1];
                // Several legacy readers get text in a temporary buffer, then
                // convert it immediately. Use that conversion as the editor type.
                if (type==='String' && /^\w+$/.test(args[3])) {
                    const next=lines.slice(i+1,i+7).join('\n').split('GetPrivateProfile')[0];
                    const use=next.match(new RegExp('\\b(atoi|atol|atof)\\s*\\(\\s*'+args[3]+'\\s*\\)'));
                    if (use) type=use[1]==='atof'?'Float':'Int';
                }
                add({service,file,fn,guards,args,type,line:i+1});
            }
        }
    }
}
scan(gs,'GS');scan(cs,'T');scan(link,'L');
const mysql = fs.readFileSync(path.join(link,'DB/Query.cpp'),'latin1').split(/\r?\n/);
for(let i=0;i<mysql.length;i++)
    for(const m of mysql[i].matchAll(/\bIni\(\s*("[^"]+")\s*,\s*("[^"]*")\s*\)/g))
        add({service:'L',file:'DB/Query.cpp',line:i+1,type:'String',args:['"MySQL"',m[1],m[2],'"Config.ini"']});
for (const row of files) if (![...result.values()].some(r=>r[0]===row[0])) throw new Error('No reader for '+row[0]);
const order=new Map(files.map((row,i)=>[row[0],i]));
const rows=[...result.values()].sort((a,b)=>order.get(a[0])-order.get(b[0]) ||
    a[1].localeCompare(b[1],'en') || a[2].localeCompare(b[2],'en',{numeric:true}));
fs.writeFileSync(path.join(catalog,'IniFields.tsv'),rows.map(r=>r.join('\t').trimEnd()).join('\n')+'\n');
console.log(rows.length+' verified fields in '+files.length+' INI configurations.');
