using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("Проверка обмена с 1С")]
[assembly: AssemblyProduct("Склад и контейнеры")]
[assembly: AssemblyDescription("Локальная проверка типа базы и доступности каталога OData")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

namespace WarehouseLinkCheck
{
    internal sealed class Window : Form
    {
        static readonly Color Ink=Color.FromArgb(22,46,63), Steel=Color.FromArgb(70,91,108),
            Accent=Color.FromArgb(0,103,102), Pale=Color.FromArgb(234,244,245);
        readonly ComboBox bases, delivery;
        readonly Label kind;
        readonly Button open, test, copy, save;
        readonly TextBox report;
        string outcome = Check.NoTest;
        bool busy;

        T Place<T>(T c, int x,int y,int w,int h) where T: Control
        {
            c.SetBounds(x,y,w,h);
            Controls.Add(c);
            return c;
        }
        Label Caption(string value,int x,int y,int w,int h, float size, Color foreground, bool bold=false)
        {
            return Place(new Label { Text=value, ForeColor=foreground, UseMnemonic=false,
                Font=new Font("Segoe UI",size,bold? FontStyle.Bold:FontStyle.Regular), AutoSize=false,
                TextAlign=ContentAlignment.MiddleLeft },x,y,w,h);
        }
        ComboBox Pick(int y, int width)
        {
            return Place(new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Standard,
                           BackColor=Color.White,ForeColor=Ink, IntegralHeight=true, MaxDropDownItems=12 },26,y,width,30);
        }
        Button ActionButton(string value,int x,int y,int width,bool primary)
        {
            var c=new Button { Text=value, BackColor=primary?Accent:Pale,ForeColor=primary?Color.White:Ink,
                FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,UseVisualStyleBackColor=false,
                Font=new Font("Segoe UI",10f,FontStyle.Bold)};
            c.FlatAppearance.BorderSize=0;
            return Place(c,x,y,width,34);
        }

        public Window(bool demo)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Segoe UI",10f);
            Text="Проверка обмена с 1С";
            BackColor=Color.White;
            ForeColor=Ink;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(734,580);
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            AutoScroll=true;
            Caption("СКЛАД И КОНТЕЙНЕРЫ",26,12,682,22,9,Accent,true);
            Caption("Проверка обмена с 1С",24,32,685,37,18,Ink,true);
            Caption("1.  Выберите рабочую базу",26,80,687,25,11,Ink,true);
            bases=Pick(111,482);
            bases.AccessibleName="База из списка 1С";
            open=ActionButton("Другой список .v8i",521,107,187,false);
            kind=Caption("",26,145,485,53,9.5f,Steel);
            test=ActionButton("Проверить OData",521,154,187,true);
            Caption("2.  Отметьте, что доступно в самой 1С",26,210,683,27,11,Ink,true);
            Caption("В отчёте «Ведомость по товарам на складах» посмотрите меню «Ещё» или «Отправить».\r\nИщите «Создать рассылку отчётов». Сохранять или отправлять ничего не нужно.",26,238,689,49,10,Steel);
            delivery=Pick(295,682);
            delivery.AccessibleName="Варианты рассылки в 1С";
            delivery.Items.AddRange(Check.Delivery);
            delivery.SelectedIndex=0;
            Caption("3.  Результат без имени базы и адреса сервера",26,339,688,27,11,Ink,true);
            var reportPanel=Place(new Panel {BackColor=Pale},26,371,682,134);
            report=new TextBox { ReadOnly=true,Multiline=true,ShortcutsEnabled=true, WordWrap=true,
                ScrollBars=ScrollBars.Vertical, BackColor=Pale,ForeColor=Ink,BorderStyle=BorderStyle.None,
                Font=new Font("Segoe UI",10f), AccessibleName="Результат проверки" };
            report.Parent=reportPanel;
            report.SetBounds(12,7,658,122);
            copy=ActionButton("Скопировать итог",338,526,176,false);
            save=ActionButton("Сохранить итог…",524,526,184,true);
            Caption("Передайте только текст результата.",26,522,307,42,9.5f,Steel);
            bases.SelectedIndexChanged+=delegate{ outcome=Check.NoTest; RedrawStatus();};
            delivery.SelectedIndexChanged+=delegate{RedrawStatus();};
            open.Click+=delegate{
                using (var d=new OpenFileDialog { Filter="Список информационных баз 1С (*.v8i)|*.v8i",
                    Title="Выберите список баз, без подключения к 1С", CheckFileExists=true,RestoreDirectory=true })
                    if(d.ShowDialog(this)==DialogResult.OK) LoadList(d.FileName);
            };
            copy.Click+=delegate{
                try {Clipboard.SetText(report.Text); copy.Text="Скопировано"; }
                catch (Exception) {MessageBox.Show(this,"Буфер обмена занят. Можно сохранить итог в файл.");}
            };
            save.Click+=delegate{
                using (var d=new SaveFileDialog {FileName="Итог проверки 1С.txt",Filter="Текст (*.txt)|*.txt",
                    Title="Сохранить обезличенный результат",AddExtension=true,OverwritePrompt=true,RestoreDirectory=true })
                {
                    if(d.ShowDialog(this)!=DialogResult.OK)return;
                    if(!String.Equals(Path.GetExtension(d.FileName),".txt", StringComparison.OrdinalIgnoreCase)){
                        MessageBox.Show(this,"Выберите текстовый файл с расширением .txt.");return;
                    }
                    try {File.WriteAllText(d.FileName,report.Text+"\r\n",new UTF8Encoding(true));}
                    catch (Exception){ MessageBox.Show(this,"Файл не сохранён. Проверьте права на выбранную папку."); }
                }
            };
            test.Click+=RunCheck;
            if(demo)
            {
                Fill(BaseEntry.Parse("[Учебная база склада]\nConnect=WS=\"https://demo.invalid/warehouse\";"));
                bases.SelectedIndex=1;
                outcome=Check.Status(401);
                RedrawStatus();
            }
            else LoadList(BaseEntry.DefaultList);
            ResumeLayout(true);
        }

        void LoadList(string file)
        {
            try {Fill(BaseEntry.Read(file));}
            catch (Exception) {Fill(new List<BaseEntry>());}
        }
        void Fill(List<BaseEntry> items)
        {
            bases.Items.Clear();
            bases.Items.Add(items.Count>0 ? "Выберите базу из списка 1С…" : "Нет записей в локальном списке");
            foreach (var b in items) bases.Items.Add(b);
            bases.SelectedIndex=0;
        }
        void RedrawStatus()
        {
            var b=bases.SelectedItem as BaseEntry;
            test.Enabled=!busy && b!=null && b.Service!=null;
            save.Enabled=copy.Enabled=open.Enabled=bases.Enabled=delivery.Enabled=!busy;
            kind.Text= b==null ? (bases.Items.Count==1?
                "Откройте список .v8i, если он есть. Можно перейти к шагу 2.":
                "При запуске читается только список 1С этого пользователя.\r\nСетевой запрос возможен только после подтверждения.") :
                b.Kind+"\r\n"+(b.Service!=null?"Запрашивается только описание сервиса, без входа." :
                "Стандартный веб-адрес не определён. Перейдите к шагу 2.");
            copy.Text="Скопировать итог";
            test.Text=busy?"Ожидание…":"Проверить OData";
            report.Text=Check.Summary(b,outcome,delivery.SelectedIndex);
        }
        async void RunCheck(object sender,EventArgs args)
        {
            var b=bases.SelectedItem as BaseEntry;
            if (busy || b==null || b.Service==null) return;
            var permission="Разрешён ли запрос к этой рабочей базе?\r\n\r\n"+b.Service.AbsoluteUri+
                "\r\n\r\nБудет выполнен один GET к каталогу OData без логина, пароля и данных сеанса. "+
                "Переходов по другим адресам не будет. Складские документы и остатки не запрашиваются."+
                (b.Service.Scheme=="http"?"\r\n\r\nАдрес использует HTTP без шифрования.":"")+
                "\r\n\r\nЕсли доступ к этому интерфейсу не согласован, выберите «Нет».";
            if(MessageBox.Show(this,permission,"Подтверждение проверки 1С",MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            busy=true;
            outcome="Проверяем доступность каталога…";
            RedrawStatus();
            try {outcome=await Check.Service(b,Check.Options());}
            catch (Exception) {outcome="Проверка не завершена. Воспользуйтесь шагом 2.";}
            finally {busy=false;if (!IsDisposed) RedrawStatus();}
        }
    }

    internal static class EntryPoint
    {
        [STAThread] static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Window(false));
        }
    }
}
