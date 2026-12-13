using System;
using System.Drawing;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly:AssemblyTitle("CoGPU 电脑配置提交")]
[assembly:AssemblyProduct("CoGPU 第 2 组")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]

namespace CoGpu
{
    internal sealed class Collector : Form
    {
        private static readonly Color Ink=Color.FromArgb(20,38,65);
        private static readonly Color Blue=Color.FromArgb(35,91,215);
        private static readonly Color Gray=Color.FromArgb(83,100,125);
        private static readonly Color Green=Color.FromArgb(11,107,84);
        private static readonly Color Yellow=Color.FromArgb(156,74,12);
        private readonly Label heading, note, result, detail;
        private readonly TableLayoutPanel fields;
        private readonly Button action;
        private readonly CancellationTokenSource cancel=new CancellationTokenSource();
        private Delivery delivery;
        private bool retry;

        private Label TextLine(string text,float size,Color color,bool bold)
        {
            return new Label { Text=text, AutoEllipsis=true, UseMnemonic=false, Dock=DockStyle.Fill,
                Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular),
                ForeColor=color, TextAlign=ContentAlignment.MiddleLeft, Margin=new Padding(0) };
        }

        private Collector()
        {
            Text="CoGPU 电脑配置提交 · 第 2 组";
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=new Font("Microsoft YaHei UI",10f);
            ClientSize=new Size(610,455);
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;
            BackColor=Color.White;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=8,
                Padding=new Padding(30,22,30,22)};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int h in new[]{28,51,45,0,12,38,36,48})
                layout.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
            layout.Controls.Add(TextLine("CoGPU     /     第 2 组 · 硬件环境",10f,Blue,true),0,0);
            layout.Controls.Add(heading=TextLine("正在读取电脑配置",20f,Ink,true),0,1);
            layout.Controls.Add(note=TextLine("以下配置将加密发给第 2 组收集人，用于准备实验环境。",10f,Gray,false),0,2);
            var area=new Panel { Dock=DockStyle.Fill,AutoScroll=true,BackColor=Color.FromArgb(242,246,252),
                Padding=new Padding(14,8,14,8),Margin=new Padding(0)};
            fields=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
                ColumnCount=2,RowCount=0,GrowStyle=TableLayoutPanelGrowStyle.AddRows};
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,70));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
            area.Controls.Add(fields); layout.Controls.Add(area,0,3);
            layout.Controls.Add(result=TextLine("正在检测显卡和专用显存…",12f,Ink,true),0,5);
            layout.Controls.Add(detail=TextLine("发送前可以随时关闭窗口取消。",9.5f,Gray,false),0,6);
            action=new Button {Text="取消发送",Dock=DockStyle.Right,Width=142,FlatStyle=FlatStyle.Flat,
                BackColor=Blue,ForeColor=Color.White,Margin=new Padding(0,6,0,0),Cursor=Cursors.Hand};
            action.FlatAppearance.BorderSize=0;
            layout.Controls.Add(action,0,7);
            Controls.Add(layout);
            action.Click+=async delegate { if(retry)await Send(); else Close(); };
            FormClosing+=delegate { cancel.Cancel(); };
            Shown+=async delegate { await Inspect(); };
        }

        private void Field(string model,string amount)
        {
            var left=TextLine(model,10f,Ink,false);
            var right=TextLine(amount,10f,Ink,true);
            right.TextAlign=ContentAlignment.MiddleRight;
            int index=fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute,Math.Max(Font.Height*2,35)));
            fields.Controls.Add(left,0,index);
            fields.Controls.Add(right,1,index);
        }

        private async Task Inspect()
        {
            try
            {
                var report=await Task.Run(()=>Hardware.Read());
                if(cancel.IsCancellationRequested)return;
                Field(report.os,"操作系统");
                foreach(var gpu in report.gpus) Field(gpu.model,gpu.Capacity());
                if(report.gpus.Count==0) Field("未能识别显卡","待确认");
                delivery=new Delivery(report);
                heading.Text="即将提交电脑配置";
                detail.Text="不想提交可点「取消发送」。只需运行一次。";
                for(int i=6;i>0;i--)
                {
                    result.Text=i+" 秒后自动发送";
                    await Task.Delay(1000,cancel.Token);
                }
                await Send();
            }
            catch(OperationCanceledException){}
            catch(Exception)
            {
                if(cancel.IsCancellationRequested)return;
                heading.Text="无法完成检测";
                result.Text="未能完成本次提交";result.ForeColor=Yellow;
                detail.Text="请在参加实验的 Windows 电脑上重试，或联系第 2 组。";
                action.Text="关闭";
            }
        }

        private async Task Send()
        {
            if(cancel.IsCancellationRequested)return;
            retry=false;
            action.Enabled=false; action.Text="正在提交…";
            heading.Text="正在加密提交";
            result.Text="正在连接第 2 组收件电脑…";result.ForeColor=Blue;
            detail.Text="请等待回执，无需重复打开工具。";
            bool saved=false;
            try { saved=await Task.Run(()=>delivery.TrySend(cancel.Token)); }
            catch(Exception) { /* Show a retry option without logging the report. */ }
            if(cancel.IsCancellationRequested)return;
            action.Enabled=true;
            if(saved)
            {
                heading.Text="提交成功";
                result.Text="回执号  "+delivery.Receipt;result.ForeColor=Green;
                detail.Text="收件电脑已确认保存。现在可以关闭窗口了。";
                action.Text="完成";
            }
            else
            {
                heading.Text="暂时无法确认收件";
                result.Text=delivery.Submitted?"尚未收到成功回执":"未连接到收件电脑，配置尚未发送";
                result.ForeColor=Yellow;
                detail.Text="请联系第 2 组确认收件电脑在线，在本窗口重试可避免重复记录。";
                action.Text="重新发送";
                retry=true;
            }
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            bool first;
            using (var single=new Mutex(true,@"Local\CoGpuClassSubmit-"+ReceiverKeys.Id,out first))
            {
                if(!first)
                {
                    MessageBox.Show("采集窗口已经打开，请切换到原窗口查看。","CoGPU 第 2 组");
                    return;
                }
                try { Application.Run(new Collector()); }
                finally { single.ReleaseMutex(); }
            }
        }
    }
}
