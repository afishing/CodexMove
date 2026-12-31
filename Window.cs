using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.Versioning;
using System.Reflection;
[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("Codex 项目迁移助手（非官方）")]
[assembly: AssemblyVersion("1.0.1.0")]

internal sealed class Window : Form {
    static Color Ink=Color.FromArgb(24,43,55), Slate=Color.FromArgb(72,90,101),
        Teal=Color.FromArgb(0,104,91), Light=Color.FromArgb(231,243,240),
        Cloud=Color.FromArgb(242,245,247), Alert=Color.FromArgb(138,68,11);
    static readonly string StartFolder=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    Button export,import,browse,choose,scan,run,verify;
    TextBox from,to,status;
    Label how,fromLabel,toLabel,summary,notice;
    ListBox chats;
    ProgressBar bar;
    CheckBox trust;
    bool isImport,busy;
    Bundle model;
    string reviewed;
    internal Window() {
        Text="Codex 项目迁移助手  ·  非官方本地工具";
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft YaHei UI",9.5F);
        BackColor=Color.White; ForeColor=Ink;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        ClientSize=new Size(742,636);
        AutoScroll=true;
        var title=Txt("迁移一个 Codex 项目",26,14,470,38);
        title.Font=new Font(Font.FontFamily,17,FontStyle.Bold);
        var small=Txt("Windows  ·  本地处理  ·  非官方",471,18,244,30);
        small.TextAlign=ContentAlignment.MiddleRight;small.ForeColor=Slate;
        export=Btn("原电脑   /   导出项目",26,62,340,41);
        import=Btn("新电脑   /   导入项目",376,62,340,41);
        export.Click+=(s,e)=>Switch(false);
        import.Click+=(s,e)=>Switch(true);
        how=Txt("",26,109,690,30);how.ForeColor=Slate;
        fromLabel=Txt("",26,143,690,24);
        from=Box(26,171,586);
        browse=Btn("浏览…",620,168,96,32);
        from.TextChanged+=(s,e)=>ClearReview();
        browse.Click+=(s,e)=>BrowseInput();
        toLabel=Txt("",26,205,690,23);
        to=Box(26,233,586);
        choose=Btn("选择…",620,230,96,32);
        choose.Click+=(s,e)=>BrowseOutput();
        to.TextChanged+=(s,e)=>{trust.Checked=false;RefreshButtons();};
        scan=Btn("检查会话",26,275,122,34);
        scan.Click+=(s,e)=>Go(false);
        verify=Btn("独立校验 ZIP…",574,275,142,34);
        verify.Click+=(s,e)=>VerifyPackage();
        summary=Txt("",161,274,408,36);
        chats=new ListBox {IntegralHeight=false,HorizontalScrollbar=true,BorderStyle=BorderStyle.FixedSingle,BackColor=Cloud,ForeColor=Ink};
        Place(chats,26,319,690,108);
        notice=Txt("",26,430,690,50);notice.ForeColor=Alert;
        trust=new CheckBox {AutoSize=false,UseVisualStyleBackColor=true};
        Place(trust,26,480,690,32);
        trust.CheckedChanged+=(s,e)=>RefreshButtons();
        status=Box(26,525,491);
        status.Multiline=true; status.ReadOnly=true;status.BackColor=Color.White;status.ForeColor=Slate;
        status.BorderStyle=BorderStyle.None;status.Height=84;status.ScrollBars=ScrollBars.Vertical;
        run=Btn("",527,524,189,43);
        run.Click+=(s,e)=>Go(true);
        bar=new ProgressBar{Style=ProgressBarStyle.Marquee,Visible=false,MarqueeAnimationSpeed=25};
        Place(bar,527,578,189,4);
        var foot=Txt("仅添加新文件和新会话，发现冲突即停止。",26,605,690,22);
        foot.Font=new Font(Font.FontFamily,8.5F);foot.ForeColor=Slate;
        FormClosing+=(s,e)=>{ if(busy)e.Cancel=true; };
        Switch(false);
    }
    void Place(Control c,int x,int y,int w,int h) {c.SetBounds(x,y,w,h);Controls.Add(c);}
    Label Txt(string text,int x,int y,int w,int h) {
        var c=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true};
        Place(c,x,y,w,h);return c;
    }
    TextBox Box(int x,int y,int w) {
        var c=new TextBox {BorderStyle=BorderStyle.FixedSingle};Place(c,x,y,w,28);return c;
    }
    Button Btn(string text,int x,int y,int w,int h) {
        var c=new Button{Text=text,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=Cloud,ForeColor=Ink};
        c.FlatAppearance.BorderSize=0;Place(c,x,y,w,h);return c;
    }
    void Switch(bool mode) {
        isImport=mode;from.Text=to.Text="";
        export.BackColor=mode?Cloud:Teal;export.ForeColor=mode?Ink:Color.White;
        import.BackColor=mode?Teal:Cloud;import.ForeColor=mode?Color.White:Ink;
        how.Text=mode?"先登录同一账号和工作空间，再完全退出 ChatGPT、Codex 及编辑器插件。":"先在原会话按 Ctrl + Shift + C 复制项目路径，保存工作并完全退出 ChatGPT 和 Codex。";
        fromLabel.Text=mode?"1     选择原电脑生成的 ZIP 迁移包，无需解压":"1     粘贴或选择项目根目录";
        toLabel.Text=mode?"2     项目的新路径。选择上级目录后，工具会自动补全文件夹名":"2     迁移包保存位置。请选择项目之外的私有本地目录，避免自动同步。";
        trust.Text=mode?"我确认迁移包来自我本人，已核对会话和目标路径，允许备份并写入本机索引。":"我已核对会话，了解 ZIP 未加密，可能含有密钥、.env、Git 历史和对话中的私密信息。";
        run.Text=mode?"备份并导入":"生成迁移包";
        ClearReview();
    }
    void ClearReview() {
        model=null;reviewed=null;chats.Items.Clear();trust.Checked=false;
        summary.Text="检查会话后，请选择第 2 项路径并确认。";
        notice.Text=isImport?"仅使用自己生成的 ZIP。导入会在原有项目旁新增项目，不会覆盖同名目录。":"将打包项目内的普通文件，包括隐藏文件。目录外的附件、工作树和全局配置需另行处理。";
        status.Text=isImport?"导入前会自动备份原有索引。两台电脑的 Codex 数据库结构需要兼容。":"支持单文件夹本地项目。请保留原项目，直到在新电脑确认文件与会话完整。";
        RefreshButtons();
    }
    void RefreshButtons() {
        if(run==null)return;
        foreach(Control c in new Control[]{export,import,browse,choose,from,to})c.Enabled=!busy;
        trust.Enabled=!busy&&model!=null;
        verify.Enabled=!busy;
        scan.Enabled=!busy&&!String.IsNullOrWhiteSpace(from.Text);
        scan.BackColor=scan.Enabled?Light:Cloud;
        run.Enabled=trust.Enabled&&trust.Checked&&!String.IsNullOrWhiteSpace(to.Text);
        run.BackColor=run.Enabled?Teal:Cloud;run.ForeColor=run.Enabled?Color.White:Slate;
        bar.Visible=busy;
    }
    static string PickFolder(string start,string prompt,IWin32Window parent) {
        using(var f=new FolderBrowserDialog {Description=prompt,SelectedPath=start,ShowNewFolderButton=true})
            return f.ShowDialog(parent)==DialogResult.OK?f.SelectedPath:null;
    }
    void BrowseInput() {
        if(isImport) {
            using(var f=new OpenFileDialog {Title="选择你本人生成的迁移包",Filter="项目迁移包 (*.zip)|*.zip",CheckFileExists=true,RestoreDirectory=true,InitialDirectory=StartFolder})
                if(f.ShowDialog(this)==DialogResult.OK){to.Text="";from.Text=f.FileName;Go(false);}
        } else {
            var p=PickFolder(StartFolder,"选择原项目根目录",this);
            if(p!=null){to.Text="";from.Text=p;Go(false);}
        }
    }
    string SuggestedName() {
        string n="Codex";
        if(model!=null)n=Path.GetFileName(model.Root);
        return n+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip";
    }
    void BrowseOutput() {
        if(isImport) {
            if(model==null){MessageBox.Show(this,"请先选择迁移包并检查会话。");return;}
            var p=PickFolder(StartFolder,"选择项目的上级目录。工具会在这里新建一个项目文件夹。",this);
            if(p!=null)to.Text=Path.Combine(p,Path.GetFileName(model.Root));
        } else {
            using(var f=new SaveFileDialog {Title="新建一个 ZIP 文件",Filter="项目迁移包 (*.zip)|*.zip",DefaultExt="zip",AddExtension=true,FileName=SuggestedName(),InitialDirectory=StartFolder,RestoreDirectory=true})
                if(f.ShowDialog(this)==DialogResult.OK)to.Text=f.FileName;
        }
    }
    static string Input(TextBox s) {return s.Text.Trim().Trim('"');}
    void ShowReview(Bundle b,Transfer t) {
        model=b;chats.Items.Clear();
        foreach(var chat in b.Chats)chats.Items.Add(chat.ToString());
        int archived=b.Chats.Count(c=>Transfer.Val(c.Values,"archived")=="1");
        summary.Text="共 "+b.Chats.Count+" 条会话（含 "+archived+" 条归档），列表会全部迁移   ·   "+b.Name;
        
        if(b.Notices.Count>0)notice.Text=String.Join(" ",b.Notices);
        status.Text=(isImport?"备份目录  "+t.BackupParent:"来源  "+b.Root)+"\r\n索引  "+t.Db;
        if(b.Notices.Count>0)MessageBox.Show(this,String.Join("\r\n",b.Notices)+"\r\n\r\n请确认可接受这些限制后再继续。","部分内容未包含",MessageBoxButtons.OK,MessageBoxIcon.Warning);
    }
    async void VerifyPackage() {
        if(busy)return;
        string path;
        using(var dialog=new OpenFileDialog {Title="仅校验本人生成的迁移包，不执行导入",Filter="项目迁移包 (*.zip)|*.zip",CheckFileExists=true,RestoreDirectory=true,InitialDirectory=StartFolder}) {
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            path=dialog.FileName;
        }
        // Keep this separate from import review and never grant permission to import.
        trust.Checked=false;
        var previous=status.Text;
        busy=true;RefreshButtons();status.Text="正在逐项校验 ZIP，未执行导入…";
        try {
            var result=await Task.Run(()=>Transfer.VerificationSummary(Transfer.VerifyArchive(path)));
            MessageBox.Show(this,result,"独立校验  ·  "+Path.GetFileName(path),MessageBoxButtons.OK,MessageBoxIcon.Information);
        } catch(Exception ex) {
            MessageBox.Show(this,ex.Message,"校验未通过",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        } finally {
            status.Text=previous;busy=false;RefreshButtons();
        }
    }
    async void Go(bool action) {
        if(busy)return;
        string src=Input(from),target=Input(to);
        if(!action)ClearReview();
        if(action && (!trust.Checked||model==null))return;
        if(action && isImport && MessageBox.Show(this,"即将新增 "+model.Chats.Count+" 条会话，并恢复项目到\r\n"+target+"\r\n\r\n这是非官方导入，会写入本机 Codex 索引。是否已退出应用并继续？","确认导入",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        busy=true;RefreshButtons();status.Text="正在检查…";
        try {
            var t=Transfer.Here();
            var reporter=new Progress<string>(msg=>{if(busy)status.Text=msg;});
            t.Progress=msg=>((IProgress<string>)reporter).Report(msg);
            if(!action) {
                Bundle b=await Task.Run(()=> {
                    if(isImport) {
                        var h=Transfer.ManifestHash(src);
                        var v=Transfer.Preview(src);
                        if(Transfer.ManifestHash(src)!=h)throw new IOException("包已更改，请重新选择。");
                        reviewed=h;return v;
                    }
                    var found=t.Scan(src);reviewed=Transfer.Key(found);return found;
                });
                ShowReview(b,t);
            } else {
                string done=await Task.Run(()=> {
                    Transfer.Closed();
                    if(isImport) {
                        var snap=t.Import(src,target,Transfer.Closed,reviewed);
                        return "已添加 "+model.Chats.Count+" 条会话。请重新打开 Codex，核对项目、首尾消息及原有会话。\r\n\r\n项目目录\r\n"+target+"\r\n\r\n导入前的索引备份\r\n"+snap;
                    }
                    if(!target.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))throw new IOException("请使用 .zip 文件名。");
                    var fresh=t.Scan(src);
                    if(Transfer.Key(fresh)!=reviewed)throw new IOException("项目会话列表或内容已变化。请重新检查会话。");
                    t.Export(fresh,target);
                    return "已导出并校验 "+fresh.Chats.Count+" 条会话和 "+fresh.Parts.Count(p=>p.Hash!=null&&p.Path.StartsWith("project/"))+" 个项目文件。\r\n\r\n请把迁移包和工具一起带到新电脑。迁移包未加密，请妥善保管。\r\n\r\n"+target;
                });
                model=null;trust.Checked=false;status.Text=done;
                summary.Text="操作完成，详情见下方。";
                MessageBox.Show(this,done,"完成",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        } catch(Exception ex) {
            string msg=ex is PathTooLongException?"文件路径过长。请使用较短的新项目路径或缩短源目录路径。":ex.Message;
            status.Text=msg;trust.Checked=false;
            MessageBox.Show(this,msg,"操作已停止",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        } finally {busy=false;RefreshButtons();}
    }
    [STAThread]
    public static void Main() {
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var form=new Window())Application.Run(form);
    }
}

