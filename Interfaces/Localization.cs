using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Interfaces
{
    /// <summary>
    /// User interface language. The Ukrainian text in the code is the key; other languages are
    /// "Lang/&lt;code&gt;.txt" resources of this assembly with lines "Ukrainian text = translation"
    /// (\n for a line break). A text without a translation is shown in Ukrainian.
    /// Chosen in the settings, stored in the registry, applied at the next start.
    /// </summary>
    public static class L
    {
        public const string Ukrainian = "uk";
        public const string English = "en";

        /// <summary>code - name shown in the language list</summary>
        public static readonly KeyValuePair<string, string>[] Languages =
        {
            new KeyValuePair<string, string>(Ukrainian, "Українська"),
            new KeyValuePair<string, string>(English, "English"),
        };

        static Dictionary<string, string> table = new Dictionary<string, string>();

        public static string Language { get; private set; } = Ukrainian;

        /// <summary>
        /// Switch the language for the texts created from now on (call before the first form)
        /// </summary>
        public static void SetLanguage(string code)
        {
            code = Languages.Any(l => l.Key == code) ? code : Ukrainian;
            Language = code;
            table = code == Ukrainian ? new Dictionary<string, string>() : LoadTable(code);

            var culture = new CultureInfo(code == Ukrainian ? "uk-UA" : "en-US");
            Thread.CurrentThread.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
        }

        static Dictionary<string, string> LoadTable(string code)
        {
            var result = new Dictionary<string, string>();
            Assembly asm = typeof(L).Assembly;
            string name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(".Lang." + code + ".txt", StringComparison.OrdinalIgnoreCase));
            if (name == null)
                return result;

            using (Stream s = asm.GetManifestResourceStream(name))
            using (var reader = new StreamReader(s, Encoding.UTF8))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line.StartsWith("#"))
                        continue;
                    int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                    if (eq <= 0)
                        continue;
                    string key = Unescape(line.Substring(0, eq));
                    string value = Unescape(line.Substring(eq + 3));
                    if (value.Length > 0)
                        result[key] = value;
                }
            }
            return result;
        }

        static string Unescape(string text)
        {
            return text.Replace("\\n", "\n").Replace("\\t", "\t");
        }

        /// <summary>
        /// Translation of a Ukrainian text (unchanged if there is none)
        /// </summary>
        public static string T(string text)
        {
            if (String.IsNullOrEmpty(text) || table.Count == 0)
                return text;
            if (table.TryGetValue(text, out string value))
                return value;

            // keep spaces / line breaks around the text ("Помилка: ", "\nТак - ...")
            string trimmed = text.Trim();
            if (trimmed.Length != text.Length && trimmed.Length > 0 && table.TryGetValue(trimmed, out value))
            {
                int start = text.IndexOf(trimmed, StringComparison.Ordinal);
                return text.Substring(0, start) + value + text.Substring(start + trimmed.Length);
            }
            return text;
        }

        /// <summary>
        /// Translated format string, then String.Format
        /// </summary>
        public static string T(string format, params object[] args)
        {
            return String.Format(T(format), args);
        }

        /// <summary>
        /// Translate the texts of a form or control and everything in it: controls, menus, context menus,
        /// list items, grid columns. Safe to call more than once.
        /// </summary>
        public static void Apply(Control root)
        {
            if (root == null || table.Count == 0)
                return;

            ApplyControl(root);

            // context menus and tool strips kept in fields (not in Controls)
            for (Type t = root.GetType(); t != null && t != typeof(Control); t = t.BaseType)
            {
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    if (typeof(ToolStrip).IsAssignableFrom(f.FieldType))
                        ApplyItems((f.GetValue(root) as ToolStrip)?.Items);
                    else if (typeof(ToolTip).IsAssignableFrom(f.FieldType) && f.GetValue(root) is ToolTip tip)
                        ApplyToolTip(tip, root);
                }
            }
        }

        static void ApplyControl(Control c)
        {
            // user input / values: text boxes, numbers, combo boxes (setting Text would change the selection)
            if (!(c is TextBoxBase) && !(c is UpDownBase) && !(c is ComboBox))
                c.Text = T(c.Text);

            switch (c)
            {
                case ToolStrip strip:
                    ApplyItems(strip.Items);
                    break;
                case ListBox list:
                    TranslateItems(list.Items);
                    break;
                case ComboBox combo:
                    int selected = combo.SelectedIndex;
                    TranslateItems(combo.Items);
                    if (selected >= 0 && selected < combo.Items.Count)
                        combo.SelectedIndex = selected;
                    break;
                case DataGridView grid:
                    foreach (DataGridViewColumn col in grid.Columns)
                        col.HeaderText = T(col.HeaderText);
                    break;
                case ListView view:
                    foreach (ColumnHeader col in view.Columns)
                        col.Text = T(col.Text);
                    break;
                case TreeView tree:
                    ApplyNodes(tree.Nodes);
                    break;
            }

            if (c.ContextMenuStrip != null)
                ApplyItems(c.ContextMenuStrip.Items);

            foreach (Control child in c.Controls)
                ApplyControl(child);
        }

        static void TranslateItems(System.Collections.IList items)
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i] is string s)
                {
                    string t = T(s);
                    if (!ReferenceEquals(t, s) && t != s)
                        items[i] = t;
                }
        }

        static void ApplyItems(ToolStripItemCollection items)
        {
            if (items == null)
                return;
            foreach (ToolStripItem item in items)
            {
                item.Text = T(item.Text);
                item.ToolTipText = T(item.ToolTipText);
                if (item is ToolStripDropDownItem drop)
                    ApplyItems(drop.DropDownItems);
            }
        }

        static void ApplyNodes(TreeNodeCollection nodes)
        {
            foreach (TreeNode node in nodes)
            {
                node.Text = T(node.Text);
                ApplyNodes(node.Nodes);
            }
        }

        static void ApplyToolTip(ToolTip tip, Control root)
        {
            void Walk(Control c)
            {
                string text = tip.GetToolTip(c);
                if (!String.IsNullOrEmpty(text))
                    tip.SetToolTip(c, T(text));
                foreach (Control child in c.Controls)
                    Walk(child);
            }
            Walk(root);
        }
    }
}
