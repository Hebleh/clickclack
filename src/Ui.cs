using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ClickClack
{
    /// <summary>Small helpers so that the forms read as a list of controls and positions.</summary>
    static class Ui
    {
        public static void Setup(Form form, string title, int width, int height)
        {
            form.SuspendLayout();
            form.AutoScaleDimensions = new SizeF(96, 96);
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.Text = title;
            form.ClientSize = new Size(width, height);
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }

        public static void Finish(Form form)
        {
            form.ResumeLayout(false);
            form.PerformLayout();
        }

        public static T Add<T>(Control parent, T control, int x, int y, int width, int height) where T : Control
        {
            control.SetBounds(x, y, width, height);
            parent.Controls.Add(control);
            return control;
        }

        public static Label Label(Control parent, string text, int x, int y)
        {
            return Add(parent, new Label { Text = text, AutoSize = true }, x, y, 10, 13);
        }

        public static RadioButton Radio(Control parent, string text, int x, int y)
        {
            return Add(parent, new RadioButton { Text = text, AutoSize = true }, x, y, 14, 17);
        }

        public static ComboBox Combo(Control parent, int x, int y, int width, params object[] items)
        {
            var combo = Add(parent, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, x, y, width, 21);
            combo.Items.AddRange(items);
            combo.SelectedIndex = 0;
            return combo;
        }

        public static TextBox Number(Control parent, int x, int y, int width)
        {
            return Add(parent, new TextBox { TextAlign = HorizontalAlignment.Right, MaxLength = 6, Text = "0" }, x, y, width, 20);
        }

        /// <summary>Reads a number box; anything unreadable counts as 0 and is shown as such.</summary>
        public static int Read(TextBox box, int min)
        {
            int n;
            if (!int.TryParse(box.Text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out n)) n = 0;
            if (n < min) n = min;
            string text = n.ToString(CultureInfo.InvariantCulture);
            if (box.Text != text) box.Text = text;
            return n;
        }
    }
}
