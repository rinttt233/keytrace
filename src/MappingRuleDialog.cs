using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Keytrace
{
    public class MappingRuleDialog : Form
    {
        private class KeyOption
        {
            public int Vk;
            public string Name;
            public override string ToString() { return Name; }
        }

        private readonly ComboBox fromBox;
        private readonly ComboBox toBox;

        public int SourceVk { get { KeyOption o = fromBox.SelectedItem as KeyOption; return o == null ? 0 : o.Vk; } }
        public int TargetVk { get { KeyOption o = toBox.SelectedItem as KeyOption; return o == null ? 0 : o.Vk; } }

        public MappingRuleDialog(int sourceVk, int targetVk)
        {
            Text = "添加映射规则";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Ui.Px(420), Ui.Px(200));

            Label l1 = new Label();
            l1.Text = "映射键";
            l1.Font = Ui.F12;
            l1.ForeColor = Ui.Text2;
            l1.AutoSize = true;
            l1.Location = new Point(Ui.Px(24), Ui.Px(20));
            Controls.Add(l1);

            fromBox = new ComboBox();
            fromBox.Font = Ui.F12;
            fromBox.DropDownStyle = ComboBoxStyle.DropDownList;
            fromBox.Location = new Point(Ui.Px(24), Ui.Px(46));
            fromBox.Width = Ui.Px(160);
            fromBox.DropDownHeight = Ui.Px(260);
            Controls.Add(fromBox);

            Label arrow = new Label();
            arrow.Text = "→";
            arrow.Font = Ui.F14B;
            arrow.ForeColor = Ui.Text2;
            arrow.AutoSize = true;
            arrow.Location = new Point(Ui.Px(194), Ui.Px(46));
            Controls.Add(arrow);

            Label l2 = new Label();
            l2.Text = "被映射键";
            l2.Font = Ui.F12;
            l2.ForeColor = Ui.Text2;
            l2.AutoSize = true;
            l2.Location = new Point(Ui.Px(236), Ui.Px(20));
            Controls.Add(l2);

            toBox = new ComboBox();
            toBox.Font = Ui.F12;
            toBox.DropDownStyle = ComboBoxStyle.DropDownList;
            toBox.Location = new Point(Ui.Px(236), Ui.Px(46));
            toBox.Width = Ui.Px(160);
            toBox.DropDownHeight = Ui.Px(260);
            Controls.Add(toBox);

            List<int> keys = Ui.KnownKeyIds();
            int fromIndex = 0, toIndex = 1;
            for (int i = 0; i < keys.Count; i++)
            {
                KeyOption opt = new KeyOption();
                opt.Vk = keys[i];
                opt.Name = Ui.KeyName(keys[i]);
                fromBox.Items.Add(opt);
                toBox.Items.Add(opt);
                if (opt.Vk == sourceVk) fromIndex = i;
                if (opt.Vk == targetVk) toIndex = i;
            }
            if (fromIndex >= keys.Count) fromIndex = 0;
            if (toIndex >= keys.Count) toIndex = keys.Count > 1 ? 1 : 0;
            if (toIndex == fromIndex && keys.Count > 1) toIndex = fromIndex == 0 ? 1 : 0;
            fromBox.SelectedIndex = fromIndex;
            toBox.SelectedIndex = toIndex;

            Label hint = new Label();
            hint.Text = "只能从列表里选键盘上存在的按键；按下左边这个键会变成右边那个键。";
            hint.Font = Ui.F10;
            hint.ForeColor = Ui.Text3;
            hint.AutoSize = true;
            hint.Location = new Point(Ui.Px(24), Ui.Px(80));
            Controls.Add(hint);

            Button ok = new Button();
            ok.Text = "确定";
            ok.Font = Ui.F12;
            ok.FlatStyle = FlatStyle.System;
            ok.Location = new Point(Ui.Px(252), Ui.Px(140));
            ok.Width = Ui.Px(78);
            ok.Height = Ui.Px(32);
            ok.Click += delegate
            {
                if (SourceVk == 0 || TargetVk == 0)
                {
                    MessageBox.Show(this, "请选择两个按键。", "Keytrace");
                    return;
                }
                if (SourceVk == TargetVk)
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
            cancel.Location = new Point(Ui.Px(338), Ui.Px(140));
            cancel.Width = Ui.Px(60);
            cancel.Height = Ui.Px(32);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
