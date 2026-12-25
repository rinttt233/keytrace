using System;
using System.Drawing;
using System.Windows.Forms;

namespace Keytrace
{
    public class MappingRuleDialog : Form
    {
        private readonly Recorder recorder;
        private KeyCombo sourceCombo;
        private KeyCombo targetCombo;
        private readonly Button fromBtn;
        private readonly Button toBtn;
        private readonly Label status;
        private int capturing; // 0 无, 1 映射键, 2 被映射键

        public KeyCombo SourceCombo { get { return sourceCombo; } }
        public KeyCombo TargetCombo { get { return targetCombo; } }

        public MappingRuleDialog(KeyCombo source, KeyCombo target, Recorder recorder)
        {
            this.recorder = recorder;
            sourceCombo = source == null ? new KeyCombo() : source.Clone();
            targetCombo = target == null ? new KeyCombo() : target.Clone();

            Text = "添加映射规则";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Ui.Px(600), Ui.Px(266));

            Label l1 = new Label();
            l1.Text = "映射键（按下的键）";
            l1.Font = Ui.F12;
            l1.ForeColor = Ui.Text2;
            l1.AutoSize = true;
            l1.Location = new Point(Ui.Px(24), Ui.Px(18));
            Controls.Add(l1);

            fromBtn = new Button();
            fromBtn.Font = Ui.F13;
            fromBtn.FlatStyle = FlatStyle.System;
            fromBtn.Location = new Point(Ui.Px(24), Ui.Px(44));
            fromBtn.Size = new Size(Ui.Px(250), Ui.Px(36));
            fromBtn.Click += delegate { StartCapture(1); };
            Controls.Add(fromBtn);

            Label arrow = new Label();
            arrow.Text = "→";
            arrow.Font = Ui.F14B;
            arrow.ForeColor = Ui.Text2;
            arrow.AutoSize = true;
            arrow.Location = new Point(Ui.Px(279), Ui.Px(48));
            Controls.Add(arrow);

            Label l2 = new Label();
            l2.Text = "被映射键（变成的键）";
            l2.Font = Ui.F12;
            l2.ForeColor = Ui.Text2;
            l2.AutoSize = true;
            l2.Location = new Point(Ui.Px(302), Ui.Px(18));
            Controls.Add(l2);

            toBtn = new Button();
            toBtn.Font = Ui.F13;
            toBtn.FlatStyle = FlatStyle.System;
            toBtn.Location = new Point(Ui.Px(302), Ui.Px(44));
            toBtn.Size = new Size(Ui.Px(274), Ui.Px(36));
            toBtn.Click += delegate { StartCapture(2); };
            Controls.Add(toBtn);

            Button fromPick = new Button();
            fromPick.Text = "手动选择…";
            fromPick.Font = Ui.F11;
            fromPick.FlatStyle = FlatStyle.System;
            fromPick.Location = new Point(Ui.Px(24), Ui.Px(86));
            fromPick.Width = Ui.Px(140);
            fromPick.Height = Ui.Px(28);
            fromPick.Click += delegate
            {
                if (capturing != 0) { recorder.CancelCapture(); capturing = 0; RefreshButtons(); }
                int init = sourceCombo.Keys.Count > 0 ? sourceCombo.Keys[sourceCombo.Keys.Count - 1] : 0x41;
                using (KeyPickDialog pick = new KeyPickDialog(init))
                {
                    if (pick.ShowDialog(this) != DialogResult.OK) return;
                    sourceCombo = new KeyCombo(new int[] { pick.SelectedVk });
                    status.Text = "已手动选择映射键：" + sourceCombo.Text;
                    RefreshButtons();
                }
            };
            Controls.Add(fromPick);

            Button toPick = new Button();
            toPick.Text = "手动选择…";
            toPick.Font = Ui.F11;
            toPick.FlatStyle = FlatStyle.System;
            toPick.Location = new Point(Ui.Px(302), Ui.Px(86));
            toPick.Width = Ui.Px(140);
            toPick.Height = Ui.Px(28);
            toPick.Click += delegate
            {
                if (capturing != 0) { recorder.CancelCapture(); capturing = 0; RefreshButtons(); }
                int init = targetCombo.Keys.Count > 0 ? targetCombo.Keys[targetCombo.Keys.Count - 1] : 0x42;
                using (KeyPickDialog pick = new KeyPickDialog(init))
                {
                    if (pick.ShowDialog(this) != DialogResult.OK) return;
                    targetCombo = new KeyCombo(new int[] { pick.SelectedVk });
                    status.Text = "已手动选择被映射键：" + targetCombo.Text;
                    RefreshButtons();
                }
            };
            Controls.Add(toPick);

            Label hint = new Label();
            hint.Text = "点上面的框开始监听，然后按下按键或按键组合（如 Ctrl+Shift+A）自动填入，Esc 取消；也可以点「手动选择」从列表里选单个键。";
            hint.Font = Ui.F10;
            hint.ForeColor = Ui.Text3;
            hint.Location = new Point(Ui.Px(24), Ui.Px(122));
            hint.Size = new Size(Ui.Px(552), Ui.Px(44));
            Controls.Add(hint);

            status = new Label();
            status.Font = Ui.F11;
            status.ForeColor = Ui.Text2;
            status.Location = new Point(Ui.Px(24), Ui.Px(168));
            status.Size = new Size(Ui.Px(552), Ui.Px(20));
            Controls.Add(status);

            Button ok = new Button();
            ok.Text = "确定";
            ok.Font = Ui.F12;
            ok.FlatStyle = FlatStyle.System;
            ok.Location = new Point(Ui.Px(424), Ui.Px(208));
            ok.Width = Ui.Px(78);
            ok.Height = Ui.Px(32);
            ok.Click += delegate
            {
                if (capturing != 0) { recorder.CancelCapture(); capturing = 0; }
                if (!sourceCombo.IsValid() || !targetCombo.IsValid())
                {
                    MessageBox.Show(this, "请先点击两个框，分别按下映射键和被映射键。", "Keytrace");
                    return;
                }
                if (sourceCombo.Signature == targetCombo.Signature)
                {
                    MessageBox.Show(this, "映射键和被映射键不能相同。", "Keytrace");
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Font = Ui.F12;
            cancel.FlatStyle = FlatStyle.System;
            cancel.Location = new Point(Ui.Px(510), Ui.Px(208));
            cancel.Width = Ui.Px(66);
            cancel.Height = Ui.Px(32);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = null;
            CancelButton = cancel;
            RefreshButtons();
            status.Text = "点击上面的框开始监听按键";
            FormClosed += delegate { recorder.CancelCapture(); };
        }

        private void RefreshButtons()
        {
            fromBtn.Text = sourceCombo != null && sourceCombo.Keys.Count > 0 ? sourceCombo.Text : "点击这里按键…";
            toBtn.Text = targetCombo != null && targetCombo.Keys.Count > 0 ? targetCombo.Text : "点击这里按键…";
        }

        private void StartCapture(int which)
        {
            if (capturing != 0) recorder.CancelCapture();
            capturing = which;
            fromBtn.Text = which == 1 ? "请按下按键…" : (sourceCombo.Keys.Count > 0 ? sourceCombo.Text : "点击这里按键…");
            toBtn.Text = which == 2 ? "请按下按键…" : (targetCombo.Keys.Count > 0 ? targetCombo.Text : "点击这里按键…");
            status.Text = which == 1 ? "正在监听映射键…（Esc 取消）" : "正在监听被映射键…（Esc 取消）";
            recorder.StartCapture(delegate (KeyCombo combo)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(delegate { OnCaptured(which, combo); }));
                }
                catch { }
            });
        }

        private void OnCaptured(int which, KeyCombo combo)
        {
            if (capturing != which) return;
            capturing = 0;
            if (combo == null)
            {
                status.Text = "已取消监听";
            }
            else if (which == 1)
            {
                sourceCombo = combo;
                status.Text = "已识别映射键：" + combo.Text;
            }
            else
            {
                targetCombo = combo;
                status.Text = "已识别被映射键：" + combo.Text;
            }
            RefreshButtons();
        }
    }
}
