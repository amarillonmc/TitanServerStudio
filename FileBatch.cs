using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Xml.Linq;

namespace TitanServerStudio
{
    // Stage on the destination volume. The journal includes newly created files.
    internal sealed class FileBatch
    {
        internal static string History = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TitanServerStudio","History");
        readonly Dictionary<string,byte[]> original = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,byte[]> next = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        internal void ClearPending(){next.Clear();}
        internal byte[] Track(string path)
        {
            path=Path.GetFullPath(path);
            byte[] data;
            if(!original.TryGetValue(path,out data)) original.Add(path,data=File.Exists(path)?File.ReadAllBytes(path):null);
            return data==null?null:(byte[])data.Clone();
        }
        internal void Put(string path,byte[] data)
        {
            path=Path.GetFullPath(path); if(!original.ContainsKey(path))Track(path);
            next[path]=(byte[])data.Clone();
        }
        static string Hash(byte[] b)
        {
            if(b==null)return "-";
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b));
        }
        static string DiskHash(string p){return Hash(File.Exists(p)?File.ReadAllBytes(p):null);}
        static void Store(string file,byte[] bytes)
        {
            using(var s=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {s.Write(bytes,0,bytes.Length);s.Flush(true);}
        }
        static void Locked(Action action)
        {
            using(var mutex=new Mutex(false,@"Local\TitanServerStudio.Save.v1"))
            {
                bool acquired;
                try { acquired=mutex.WaitOne(10000); }catch(AbandonedMutexException){acquired=true;}
                if(!acquired)throw new IOException(UiText.Get("另一个窗口正在保存，请稍后重试。"));
                try{action();}finally{mutex.ReleaseMutex();}
            }
        }
        static void Rollback(string journal)
        {
            var doc=XDocument.Load(journal);
            foreach(var e in doc.Root.Elements().Reverse())
            {
                string dest=(string)e.Attribute("path"),backup=(string)e.Attribute("backup"),tmp=(string)e.Attribute("tmp");
                string before=(string)e.Attribute("before"),after=(string)e.Attribute("after");
                if(File.Exists(backup)){
                    if(DiskHash(dest)!=after)throw new IOException(UiText.Get("回滚前发现文件已被修改，请核对：")+dest+UiText.Get("，备份：")+backup);
                    File.Replace(backup,dest,null);
                } else if(before=="-" && !File.Exists(tmp) && File.Exists(dest)){
                    if(DiskHash(dest)!=after)throw new IOException(UiText.Get("新建文件已被其他程序改动：")+dest);
                    File.Delete(dest);
                }
                if(File.Exists(tmp))File.Delete(tmp);
            }
            File.Move(journal,Path.Combine(Path.GetDirectoryName(journal),"rolled-back.xml"));
        }
        static void RecoverAll()
        {
            if(Directory.Exists(History))foreach(var p in Directory.GetFiles(History,"pending.xml",SearchOption.AllDirectories))Rollback(p);
        }
        internal static void Recover(){Locked(RecoverAll);}
        internal void Commit()
        {
            Locked(()=>{
                RecoverAll();
                foreach(var v in original)
                    if(DiskHash(v.Key)!=Hash(v.Value))throw new IOException(UiText.Get("文件已在外部更改，请重新打开：")+v.Key);
                var changed=next.Where(p=>Hash(p.Value)!=Hash(original[p.Key])).ToArray();
                if(changed.Length==0){next.Clear();return;}
                string id=Guid.NewGuid().ToString("N"), folder=Path.Combine(History,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+id);
                Directory.CreateDirectory(folder);
                string journal=Path.Combine(folder,"pending.xml");
                var root=new XElement("files");
                try{
                    foreach(var v in changed){
                        string directory=Path.GetDirectoryName(v.Key);
                        Directory.CreateDirectory(directory);
                        string seq=(root.Elements().Count()+1).ToString("D3");
                        string staging=Path.Combine(directory,".titan-"+id+"-"+seq);
                        string tmp=staging+".tmp",backup=staging+".bak";
                        var e=new XElement("file",new XAttribute("path",v.Key),new XAttribute("tmp",tmp),new XAttribute("backup",backup),
                            new XAttribute("before",Hash(original[v.Key])),new XAttribute("after",Hash(v.Value)));
                        root.Add(e);
                        if(original[v.Key]!=null){
                            string leaf=Path.GetFileName(v.Key);
                            string name=leaf.Length<=120?seq+"-"+leaf:seq+"-original";
                            Store(Path.Combine(folder,name),original[v.Key]); e.SetAttributeValue("original",name);
                        }
                        Store(tmp,v.Value);
                    }
                    using(var s=new FileStream(journal+".new",FileMode.CreateNew,FileAccess.Write,FileShare.None)){root.Save(s);s.Flush(true);}
                    File.Move(journal+".new",journal);
                    foreach(var e in root.Elements()){
                        string dest=(string)e.Attribute("path"),tmp=(string)e.Attribute("tmp"),backup=(string)e.Attribute("backup");
                        if(original[dest]==null)File.Move(tmp,dest);
                        else {
                            File.Replace(tmp,dest,backup);
                            if(DiskHash(backup)!=(string)e.Attribute("before"))throw new IOException(UiText.Get("保存过程中原件发生变化：")+dest);
                        }
                    }
                    File.Move(journal,Path.Combine(folder,"saved.xml"));
                }catch{
                    if(File.Exists(journal))Rollback(journal);
                    else foreach(var e in root.Elements())File.Delete((string)e.Attribute("tmp"));
                    throw;
                }
                foreach(var v in changed)original[v.Key]=v.Value;
                next.Clear();
                foreach(var e in root.Elements()){string backup=(string)e.Attribute("backup");if(File.Exists(backup))File.Delete(backup);}
            });
        }
    }
}
