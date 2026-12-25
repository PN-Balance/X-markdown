using System;
using System.IO;
using System.Text;

class DocumentFileTests {
    static void Check(bool ok,string message){
        if(!ok)throw new Exception(message);
    }
    static void Main(){
        const string file="note.md";
        var utf8=new UTF8Encoding(true,true);
        string baseline,external,current;
        Check(DocumentFile.TryWrite(file,"one\r\n",utf8,false,null,out baseline),"new file");
        Check(baseline==DocumentFile.Fingerprint(File.ReadAllBytes(file)),"BOM fingerprint");
        DateTime time=File.GetLastWriteTimeUtc(file);
        File.WriteAllText(file,"two\r\n",utf8);
        File.SetLastWriteTimeUtc(file,time);
        Check(!DocumentFile.TryWrite(file,"edits",utf8,true,baseline,out external),"same-size change");
        Check(File.ReadAllText(file)=="two\r\n","cancel preserves external text");
        Check(DocumentFile.TryWrite("copy.md","edits",utf8,false,null,out current),"save as");
        Check(File.ReadAllText(file)=="two\r\n" && File.ReadAllText("copy.md")=="edits","keep both files");
        File.WriteAllText(file,"three",utf8);
        Check(!DocumentFile.TryWrite(file,"edits",utf8,true,external,out current),"second edit during prompt");
        Check(DocumentFile.TryWrite(file,"edits",utf8,true,current,out baseline),"confirmed overwrite");
        Check(File.ReadAllText(file)=="edits","overwrite result");
        Check(DocumentFile.TryWrite(file,"next",utf8,true,baseline,out current),"subsequent save");
        File.Delete(file);
        Check(!DocumentFile.TryWrite(file,"next",utf8,true,current,out external) && external==null,"deleted");
        Check(!File.Exists(file),"no automatic recreation");
        Check(DocumentFile.TryWrite(file,"next",utf8,true,null,out current),"confirmed recreation");
        Check(Directory.GetFiles(".","*.tmp").Length==0,"temporary files cleaned up");
    }
}
