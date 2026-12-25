using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Keytrace
{
    /// <summary>手动从键盘已有按键列表里选择单个键。</summary>
    public class KeyPickDialog : Form
    {
        private class KeyOption
        {
            public int Vk;
            public override string ToString() { return Ui.KeyName(Vk); }
        }

        private readonly ComboBox box;
        private readonly List<int> vks;
        public int SelectedVk;

        public KeyPickDialog(int initialVk)
        {
            Text = "手动选择按键";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Ui.Px(380), Ui.Px(150));

            Label label = new Label();
            label.Text = "从键盘已有按键中选择一个：";
            label.Font = Ui.F12;
            label.ForeColor = Ui.Text2;
            label.AutoSize = true;
            label.Location = new Point(Ui.Px(20), Ui.Px(18));
            Controls.Add(label);

            box = new ComboBox();
            box.Font = Ui.F12;
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.IntegralHeight = false;
            box.DropDownHeight = Ui.Px(260);
            box.Location = new Point(Ui.Px(20), Ui.Px(52));
            box.Width = Ui.Px(340);
            box.Height = Ui.Px(30);
            Controls.Add(box);

            vks = Ui.KnownKeyIds();
            int selected = -1;
            for (int i = 0; i < vks.Count; i++)
            {
                KeyOption o = new KeyOption();
                o.Vk = vks[i];
                box.Items.Add(o);
                if (vks[i] == initialVk) selected = i;
            }
            if (selected < 0 && box.Items.Count > 0) selected = 0;
            box.SelectedIndex = selected;

            Button ok = new Button();
            ok.Text = "确定";
            ok.Font = Ui.F12;
            ok.FlatStyle = FlatStyle.System;
            ok.Location = new Point(Ui.Px(196), Ui.Px(100));
            ok.Width = Ui.Px(78);
            ok.Height = Ui.Px(32);
            ok.Click += delegate
            {
                KeyOption o = box.SelectedItem as KeyOption;
                if (o == null)
                {
                    MessageBox.Show(this, "请选择一个按键。", "Keytrace");
                    return;
                }
                SelectedVk = o.Vk;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Font = Ui.F12;
            cancel.FlatStyle = FlatStyle.System;
            cancel.Location = new Point(Ui.Px(282), Ui.Px(100));
            cancel.Width = Ui.Px(78);
            cancel.Height = Ui.Px(32);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
