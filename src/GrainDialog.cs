using System;
using System.Drawing;
using System.Windows.Forms;

namespace Keytrace
{
    public enum GrainUnit { Hour, Day, Week, Month }

    public class GrainDialog : Form
    {
        private readonly NumericUpDown num;
        private readonly ComboBox unit;

        public int GrainValue { get { return (int)num.Value; } }
        public GrainUnit Unit { get { return (GrainUnit)unit.SelectedIndex; } }

        public GrainDialog(int value, GrainUnit current)
        {
            Text = "统计粒度";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Ui.Px(380), Ui.Px(200));

            Label title = new Label();
            title.Text = "每";
            title.Font = Ui.F13;
            title.ForeColor = Ui.Text2;
            title.AutoSize = true;
            title.Location = new Point(Ui.Px(24), Ui.Px(26));
            Controls.Add(title);

            num = new NumericUpDown();
            num.Font = Ui.F13;
            num.Location = new Point(Ui.Px(56), Ui.Px(22));
            num.Width = Ui.Px(90);
            num.Minimum = 1;
            num.Maximum = 999;
            num.Value = Math.Max(1, Math.Min(999, value));
            Controls.Add(num);

            unit = new ComboBox();
            unit.Font = Ui.F12;
            unit.DropDownStyle = ComboBoxStyle.DropDownList;
            unit.Location = new Point(Ui.Px(156), Ui.Px(22));
            unit.Width = Ui.Px(120);
            unit.Items.AddRange(new object[] { "小时", "天", "周", "个月" });
            unit.SelectedIndex = (int)current;
            Controls.Add(unit);

            Label hint = new Label();
            hint.Text = "例如：每 2 小时、每 3 天、每 1 个月。";
            hint.Font = Ui.F10;
            hint.ForeColor = Ui.Text3;
            hint.AutoSize = true;
            hint.Location = new Point(Ui.Px(24), Ui.Px(66));
            Controls.Add(hint);

            Button ok = new Button();
            ok.Text = "确定";
            ok.Font = Ui.F12;
            ok.FlatStyle = FlatStyle.System;
            ok.Location = new Point(Ui.Px(212), Ui.Px(130));
            ok.Width = Ui.Px(78);
            ok.Height = Ui.Px(32);
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Font = Ui.F12;
            cancel.FlatStyle = FlatStyle.System;
            cancel.Location = new Point(Ui.Px(298), Ui.Px(130));
            cancel.Width = Ui.Px(78);
            cancel.Height = Ui.Px(32);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
