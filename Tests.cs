using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using WarehouseLinkCheck;

internal sealed class Fake : HttpMessageHandler
{
    internal int Calls;
    readonly int status;
    readonly byte[] payload;
    internal Fake(int code,byte[] content) {status=code; payload=content;}
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        Calls++;
        if (req.Method != HttpMethod.Get || req.RequestUri.AbsoluteUri != "https://demo.invalid/warehouse/odata/standard.odata/" ||
            req.Headers.Authorization!=null || req.Headers.Contains("Cookie")) throw new Exception("Invalid request");
        return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status){Content=new ByteArrayContent(payload)});
    }
}
internal static class Tests
{
    static int checks;
    static void CheckIt(bool b,string id){if(!b)throw new Exception(id);checks++;}
    static byte[] Bytes(string s){return Encoding.UTF8.GetBytes(s);}
    [STAThread] public static void Main()
    {
        var items=BaseEntry.Parse("\uFEFF[SecretName]\r\nConnect=ws=\"https://demo.invalid/warehouse\";Usr=\"UserSecret\";Pwd=\"PasswordSecret\";\r\nVersion=8.3\r\n[Склад]\nConnect = Srvr=\"server\";Ref=\"MyBase\";\n[F]\nConnect=File=\"C:\\dir\";\n[Second]\nConnect=WS=\"http://demo.invalid/abc/\";\n[folders]\nFolder=/");
        CheckIt(items.Count==4,"entry count");
        CheckIt(items[0].Service.AbsoluteUri=="https://demo.invalid/warehouse/odata/standard.odata/","web");
        CheckIt(items[1].Service==null && items[1].Kind.Contains("Сервер"),"direct");
        CheckIt(items[2].Service==null && items[2].Kind.StartsWith("Файловая"),"file");
        CheckIt(items[3].Service.AbsoluteUri=="http://demo.invalid/abc/odata/standard.odata/","http");
        foreach(var bad in new[]{"file:///D:/a","http://u:p@demo.invalid/erp","http://demo.invalid/x?q=1","https://demo.invalid/a#frag","http://localhost/b","https://demo.invalid/../h","https://demo.invalid/%2f", "https://demo.invalid/a%3Bw", "bad-value"})
            CheckIt(BaseEntry.Parse("[b]\nConnect=WS=\""+bad+"\";")[0].Service==null,"reject URI");
        string xml="<service xmlns=\"http://www.w3.org/2007/app\"><workspace><collection href=\"AccumulationRegister_ТоварыНаСкладах\"/></workspace></service>";
        CheckIt(Check.Document(Bytes(xml)).Contains("указан регистр"),"XML stock");
        CheckIt(Check.Document(Bytes(xml.Replace("ТоварыНаСкладах",Uri.EscapeDataString("ТоварыНаСкладах")))).Contains("указан регистр"),"URL encoded");
        CheckIt(Check.Document(Bytes(xml.Replace("ТоварыНаСкладах","Прочее"))).Contains("не найдено"),"unpublished");
        CheckIt(Check.Document(Bytes("<html>login</html>"))==Check.UnknownBody,"login html");
        CheckIt(Check.Document(Bytes("<!DOCTYPE service>"+xml))==Check.UnknownBody,"no DTD");
        CheckIt(Check.Document(Bytes(xml+"<unfinished"))==Check.UnknownBody,"bad XML");
        CheckIt(Check.Document(new byte[Check.Limit+1])==Check.UnknownBody,"too big");
        using (var h=Check.Options())
            CheckIt(!h.AllowAutoRedirect && !h.UseDefaultCredentials && h.Credentials==null && !h.PreAuthenticate && !h.UseCookies,"transport");
        foreach(int status in new[]{200,302,401,403,404,407,500}){
            var fake=new Fake(status,Bytes(xml));
            var answer=Check.Service(items[0],fake).GetAwaiter().GetResult();
            CheckIt(fake.Calls==1 && answer.StartsWith("HTTP "+status+"."),"status "+status);
            var report=Check.Summary(items[0],answer,1);
            CheckIt(!report.Contains("Secret")&&!report.Contains("demo.invalid")&&!report.Contains("warehouse"),"redaction "+status);
        }
        var actual=BaseEntry.Read(BaseEntry.DefaultList);
        Console.WriteLine("Local profiles parsed offline: "+actual.Count);
        foreach (var b in actual)
        {
            var outp=Check.Summary(b,Check.NoTest,0);
            CheckIt(!outp.Contains("://") && (b.Service==null || !outp.Contains(b.Service.Host)), "real address privacy");
            Console.WriteLine(b.Kind);
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using(var real=new Window(false))
        {
            ComboBox bases=null, choices=null;
            Button probe=null;
            TextBox report=null;
            foreach(Control c in real.Controls)
            {
                if(c is ComboBox && c.AccessibleName.StartsWith("База")) bases=(ComboBox)c;
                if(c is ComboBox && c.AccessibleName.StartsWith("Варианты")) choices=(ComboBox)c;
                if(c is Button && c.Text.Contains("OData"))probe=(Button)c;
                if(c is Panel)report=(TextBox)c.Controls[0];
            }
            CheckIt(bases.SelectedIndex==0 && !probe.Enabled,"no default check");
            CheckIt(report.Text.Contains(Check.NoTest),"no auto request");
            choices.SelectedIndex=2;
            CheckIt(report.Text.Contains(Check.Delivery[2]),"manual schedule");
            for(int i=1;i<=actual.Count;i++)
            {
                bases.SelectedIndex=i;
                CheckIt(report.Text.Contains(Check.NoTest) && probe.Enabled==(actual[i-1].Service!=null),"passive switch");
                CheckIt(!report.Text.Contains("://") && !report.Text.Contains(actual[i-1].Title),"no base name in report");
            }
        }
        using(var form=new Window(true))
        {
            form.ShowInTaskbar=false;
            form.Opacity=0;
            form.StartPosition=FormStartPosition.Manual;
            form.Location=new Point(-20000,-20000);
            form.Show();
            form.PerformLayout();
            using(var image=new Bitmap(form.Width,form.Height)){
                form.DrawToBitmap(image,new Rectangle(0,0,form.Width,form.Height));image.Save("preview.png");
            }
        }
        Console.WriteLine("PASS "+checks+" checks. No external requests.");
    }
}
