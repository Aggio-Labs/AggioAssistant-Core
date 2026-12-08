// ChatView.cs - AggioLabs.Assistant.Core: the conversation of the palette, its cards of approval
// Copyright (C) 2026  Samuel Martineau
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.
//
// A WPF view built in code (a conversation changes as it goes), put in a window of the
// application by its plugin (a PaletteSet of AutoCAD), built for Windows only (the
// net8.0-windows and net10.0-windows builds of the package). What it asks of the host beyond
// IHost is IHostView, which the host given to CoreHost.Current also fills. It wears the theme
// the host gives (IHostView.Theme), else plain colours, in the light or dark theme of the
// application, checked again when it is shown or the mouse comes over it. The brushes of a
// theme are named Dyl.<name> (Back, Surface, Text, Muted, Border, ErrorText), the names of the
// windows of DynALisp, where the Assistant started.
//
//   top       New chat, the model (Claude Sonnet or Opus, a local model of Ollama, GPT once
//             its preview is shown: ModelCatalog, kept in Preferences; going from Claude to
//             another model starts a new chat), the menu (the on/off choices of the host:
//             Allow Lisp; with GPT, its API key and Allow pay-per-use billing), Open Docs
//   banner    what to do before the first message: install Claude Code (the installer of
//             Anthropic, in a console the user sees), sign in (claude auth login, in a
//             console); for a local model, install Ollama (its page) or download the model
//             (ollama pull, in a console); for GPT, its key and pay-per-use billing, a box
//             the user ticks; Check again; and a note when ANTHROPIC_API_KEY is set
//   messages  the conversation, its text selectable, code blocks in a fixed font; a pale
//             line for each tool Claude uses (its Activity: Reading layers...), and the
//             approval card of a change (ShowCard): what it does, where, the code or the
//             command shown whole, Allow, Allow for this chat, Deny
//   input     Enter sends, Shift+Enter starts a new line; Stop ends the answer (and refuses
//             a change that waits)
//
// Ask(text) sends a question as if the user had typed it (a button of the host, Fix the
// selection...): at once when Claude Code is ready and no answer is running, else once it is
// ready or the answer ends; the last one asked wins.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AggioLabs.Assistant.Core
{
    // What the palette asks of the host: its first text, the theme (null: the plain colours of
    // the core) and whether the application is dark, the choices of its menu, and its docs.
    public interface IHostView
    {
        string Welcome { get; }
        ResourceDictionary[] Theme(bool dark);
        bool Dark();
        List<Toggle> Toggles();
        void OpenDocs();
    }

    public sealed class ChatView : UserControl
    {
        // The host as the palette sees it (CoreHost.Current, which must fill IHostView too).
        static IHostView View => CoreHost.Current as IHostView ?? throw new InvalidOperationException("The host of the Assistant does not fill IHostView.");

        // The conversation of the model chosen: Claude Code (_claude) or a model of an API (_api).
        public IChat Chat { get; private set; }
        readonly Chat _claude = new Chat();
        ApiChat _api;
        bool _quiet;   // the model list set by the code, not the user

        readonly StackPanel _list = new StackPanel();
        readonly ScrollViewer _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        readonly TextBox _input = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 44, MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly Button _send = new Button { Content = "Send", MinWidth = 64 };
        readonly Button _stop = new Button { Content = "Stop", MinWidth = 64, Visibility = Visibility.Collapsed };
        readonly ComboBox _model = new ComboBox { Width = 150 };
        readonly TextBlock _status = new TextBlock { Margin = new Thickness(0, 4, 0, 0) };
        readonly Border _banner = new Border { Padding = new Thickness(10), Margin = new Thickness(8, 0, 8, 8), CornerRadius = new CornerRadius(4), Visibility = Visibility.Collapsed };
        readonly TextBlock _bannerText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        readonly Button _install = new Button { Content = "Install Claude Code" };
        readonly Button _login = new Button { Content = "Sign in" };
        readonly Button _recheck = new Button { Content = "Check again" };
        readonly CheckBox _payPerUse = new CheckBox { Content = "Allow pay-per-use billing (OpenAI bills each use to your key)", Margin = new Thickness(0, 8, 0, 0) };
        readonly TextBlock _keyNote = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 8, 8), Visibility = Visibility.Collapsed };

        bool _ready, _checking;
        string _asked;
        readonly List<Action<string>> _pending = new List<Action<string>>();   // the cards that wait
        StackPanel _cur;           // the message being written
        readonly StringBuilder _curText = new StringBuilder();

        List<ModelChoice> _models;
        ModelChoice Choice => _model.SelectedIndex >= 0 && _models != null && _model.SelectedIndex < _models.Count ? _models[_model.SelectedIndex] : ModelCatalog.Default;
        string _action;   // what the banner offers for a model of an API: install, pull, key

        public ChatView()
        {
            SetResourceReference(BackgroundProperty, "Dyl.Back");
            SetResourceReference(ForegroundProperty, "Dyl.Text");
            IsVisibleChanged += (a, b) => { if (IsVisible) Follow(); };
            MouseEnter += (a, b) => Follow();
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 12.5;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            UseLayoutRounding = true;

            var root = new Grid();
            for (int i = 0; i < 4; i++) root.RowDefinitions.Add(new RowDefinition { Height = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

            // top
            var top = new DockPanel { Margin = new Thickness(8), LastChildFill = false };
            var newChat = new Button { Content = "New chat" };
            var docs = new Button { Content = "Open Docs" };
            var menu = new Button { Content = "\u2026", MinWidth = 28, ToolTip = "Settings of the Assistant" };
            menu.Click += (s, e) => Menu(menu);
            Chat = _claude;
            FillModels();
            newChat.Click += (s, e) => NewChat();
            docs.Click += (s, e) => OpenDocs();
            _model.SelectionChanged += (s, e) => ModelChanged();
            DockPanel.SetDock(newChat, Dock.Left);
            DockPanel.SetDock(menu, Dock.Right);
            DockPanel.SetDock(docs, Dock.Right);
            menu.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(_model, Dock.Right);
            _model.Margin = new Thickness(0, 0, 6, 0);
            top.Children.Add(newChat);
            top.Children.Add(menu);
            top.Children.Add(docs);
            top.Children.Add(_model);
            Grid.SetRow(top, 0);
            root.Children.Add(top);

            // banner
            var bp = new StackPanel();
            bp.Children.Add(_bannerText);
            bp.Children.Add(_payPerUse);
            var bb = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var b in new[] { _install, _login, _recheck }) { b.Margin = new Thickness(0, 0, 6, 0); bb.Children.Add(b); }
            bp.Children.Add(bb);
            _banner.Child = bp;
            _banner.SetResourceReference(Border.BackgroundProperty, "Dyl.Surface");
            _install.Click += (s, e) =>
            {
                if (Chat == _claude) Run(Cli.InstallCommand);
                else if (_action == "install") Open("https://ollama.com/download");
                else if (_action == "pull") Run(_api.PullCommand);
            };
            _login.Click += (s, e) =>
            {
                if (Chat == _claude) { var exe = Cli.Find(); if (exe != null) Run(Cli.LoginCommand(exe)); }
                else KeyWindow();
            };
            _payPerUse.Click += (s, e) => { SetPayPerUse(_payPerUse.IsChecked == true); Check(true); };
            _recheck.Click += (s, e) => Check(true);
            _keyNote.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.ErrorText");
            var heads = new StackPanel();
            heads.Children.Add(_banner);
            heads.Children.Add(_keyNote);
            Grid.SetRow(heads, 1);
            root.Children.Add(heads);

            // messages
            _list.Margin = new Thickness(8, 0, 8, 8);
            _scroll.Content = _list;
            Grid.SetRow(_scroll, 2);
            root.Children.Add(_scroll);

            // input
            var ip = new Grid { Margin = new Thickness(8) };
            ip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ip.RowDefinitions.Add(new RowDefinition());
            ip.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var btns = new StackPanel { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
            btns.Children.Add(_send);
            btns.Children.Add(_stop);
            Grid.SetColumn(btns, 1);
            ip.Children.Add(_input);
            ip.Children.Add(btns);
            _status.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
            Grid.SetRow(_status, 1);
            Grid.SetColumnSpan(_status, 2);
            ip.Children.Add(_status);
            Grid.SetRow(ip, 3);
            root.Children.Add(ip);

            _send.Click += (s, e) => Send();
            _stop.Click += (s, e) => { Refuse(); Chat.Stop(); };
            _input.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    e.Handled = true;
                    Send();
                }
            };

            Listen(_claude);
            var first = Choice;
            if (first.Provider != Provider.Claude) Use(first);
            else _claude.Model = first.Name;

            Content = root;
            Welcome();
            UpdateState();
        }

        void Ui(Action a) => Dispatcher.BeginInvoke(a);

        // The events of a conversation, taken only while it is the one shown.
        void Listen(IChat c)
        {
            c.Delta += t => Ui(() => { if (Chat == c) OnDelta(t); });
            c.Message += t => Ui(() => { if (Chat == c) OnMessage(t); });
            c.TurnEnd += (err, login) => Ui(() => { if (Chat == c) OnTurnEnd(err, login); });
            c.KeySource += src => Ui(() => { if (Chat == c) ShowKeyNote(src); });
            c.ToolUse += name => Ui(() => { if (Chat == c) OnToolUse(name); });
        }

        // ---- the models ---------------------------------------------------------------

        // The models offered (GPT only once its preview is shown), the one kept selected.
        void FillModels()
        {
            _quiet = true;
            _models = ModelCatalog.Shown();
            _model.Items.Clear();
            foreach (var m in _models) _model.Items.Add(m.Label);
            ModelChoice kept;
            try { kept = Preferences.Model; } catch { kept = ModelCatalog.Default; }
            _model.SelectedIndex = Math.Max(0, _models.IndexOf(kept));
            _quiet = false;
        }

        // Talks to m from now on: Claude Code for Claude, else the conversation of an API.
        void Use(ModelChoice m)
        {
            if (m.Provider == Provider.Claude)
            {
                Chat = _claude;
                _claude.Model = m.Name;
                return;
            }
            if (_api == null)
            {
                _api = new ApiChat(m);
                try { _api.OllamaUrl = Preferences.OllamaUrl; } catch { }
                Listen(_api);
            }
            else _api.Model = m.Id;
            Chat = _api;
        }

        void Select(ModelChoice m)
        {
            int i = _models.IndexOf(m);
            if (i < 0 || _model.SelectedIndex == i) return;
            _quiet = true;
            _model.SelectedIndex = i;
            _quiet = false;
        }

        static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception e) { CoreHost.Current.Say("\n--> Unable to open " + url + ": " + e.Message); }
        }

        void SetPayPerUse(bool on)
        {
            try { Preferences.PayPerUse = on; }
            catch (Exception e) { Error(e.Message); }
        }

        // The API key of OpenAI: typed in a box that hides it, kept encrypted (Preferences).
        void KeyWindow()
        {
            var w = new Window
            {
                Title = "OpenAI API key",
                Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false,
            };
            var p = new StackPanel { Margin = new Thickness(12) };
            p.Children.Add(new TextBlock
            {
                Text = "Your API key of OpenAI (platform.openai.com). It is kept encrypted on this computer, for your Windows account only, and sent only to OpenAI, which bills each use to it.",
                TextWrapping = TextWrapping.Wrap,
            });
            var box = new PasswordBox { Margin = new Thickness(0, 10, 0, 10) };
            p.Children.Add(box);
            var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var save = new Button { Content = "Save", MinWidth = 72, IsDefault = true };
            var remove = new Button { Content = "Remove", MinWidth = 72, Margin = new Thickness(6, 0, 0, 0) };
            var cancel = new Button { Content = "Cancel", MinWidth = 72, Margin = new Thickness(6, 0, 0, 0), IsCancel = true };
            save.Click += (s, e) => { w.Tag = box.Password; w.Close(); };
            remove.Click += (s, e) => { w.Tag = ""; w.Close(); };
            remove.IsEnabled = Preferences.HasKey;
            b.Children.Add(save);
            b.Children.Add(remove);
            b.Children.Add(cancel);
            p.Children.Add(b);
            w.Content = p;
            box.Focus();
            w.ShowDialog();
            if (w.Tag is string key)
            {
                try { Preferences.SetKey(key); }
                catch (Exception e) { Error(e.Message); }
                if (Chat == _api) Check(true);
            }
        }

        // ---- theme ------------------------------------------------------------------

        string _theme;

        // The theme again when the host changed it (the look of its windows), the brushes made
        // only then:
        void Follow()
        {
            if (_theme != null) SetTheme(View.Dark());
        }

        // The theme of the host (IHostView.Theme: its styles and brushes, the brushes last), else
        // the plain colours of the core, in the light or dark theme of the application:
        public void SetTheme(bool dark)
        {
            ResourceDictionary[] dicts = null;
            try { dicts = View.Theme(dark); } catch { }
            string key = (dark ? "dark" : "light") + (dicts != null ? " " + string.Join(" ", dicts.Select(d => d.GetHashCode())) : "");
            if (key == _theme) return;
            _theme = key;
            var md = Resources.MergedDictionaries;
            md.Clear();
            if (dicts != null && dicts.Length > 0) foreach (var d in dicts) md.Add(d);
            else md.Add(Plain(dark));
        }

        // The colours alone, when the host gives none:
        static ResourceDictionary Plain(bool dark)
        {
            var c = dark
                ? new Dictionary<string, string> { ["Back"] = "#252A32", ["Surface"] = "#313844", ["Text"] = "#E6EAF0", ["Muted"] = "#A3ADBC", ["Border"] = "#3C4452", ["ErrorText"] = "#FF8F85" }
                : new Dictionary<string, string> { ["Back"] = "#E9ECEF", ["Surface"] = "#FFFFFF", ["Text"] = "#1F2933", ["Muted"] = "#5F6B7A", ["Border"] = "#D5DAE0", ["ErrorText"] = "#B42318" };
            var d = new ResourceDictionary();
            foreach (var kv in c) d["Dyl." + kv.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(kv.Value));
            return d;
        }

        // ---- set-up -----------------------------------------------------------------

        // Finds Claude Code and asks whether it is signed in, on a thread of its own (it
        // takes a second or two), once, or again when asked (Check again).
        public void Check(bool again)
        {
            if (_checking || (_ready && !again)) return;
            _checking = true;
            if (Chat == _api)
            {
                var api = _api;
                _status.Text = api.Choice.Local ? "Looking for Ollama..." : "";
                new Thread(() =>
                {
                    ApiChat.Readiness r;
                    try { r = api.Check(); } catch (Exception e) { r = new ApiChat.Readiness { Problem = e.Message, Action = "" }; }
                    Ui(() => CheckedApi(api, r));
                }) { IsBackground = true, Name = "Assistant check" }.Start();
                return;
            }
            _status.Text = "Looking for Claude Code...";
            new Thread(() =>
            {
                string exe = null, version = null;
                Dictionary<string, object> st = null;
                try
                {
                    exe = Cli.Find();
                    if (exe != null) { version = Cli.Version(exe); st = Cli.AuthStatus(exe); }
                }
                catch { }
                Ui(() => Checked(exe, version, st));
            }) { IsBackground = true, Name = "Assistant check" }.Start();
        }

        void Checked(string exe, string version, Dictionary<string, object> st)
        {
            _checking = false;
            _ready = false;
            if (exe == null)
                Banner("Claude Code is not installed. Install it, then sign in with your Claude account.", install: true, login: false);
            else if (version == null)
                Banner("Claude Code does not run (" + exe + "). Install it again.", install: true, login: false);
            else if (st != null && !(JsonText.Get(st, "loggedIn") is bool b && b))
                Banner("Sign in to Claude Code with your Claude account.", install: false, login: true);
            else
            {
                _banner.Visibility = Visibility.Collapsed;
                _claude.Exe = exe;
                _ready = true;
            }
            if (Cli.ApiKeySet()) ShowKeyNote("ANTHROPIC_API_KEY");
            if (Chat != _claude) { Check(true); return; }
            _status.Text = _ready ? "Claude Code " + version : "";
            UpdateState();
            if (_ready) _input.Focus();
            SendPending();
        }

        void CheckedApi(ApiChat api, ApiChat.Readiness r)
        {
            _checking = false;
            if (Chat != api) { Check(true); return; }
            _ready = r == null;
            _action = r?.Action;
            _keyNote.Visibility = Visibility.Collapsed;
            if (r == null) _banner.Visibility = Visibility.Collapsed;
            else if (r.Action == "install") Banner(r.Problem, install: true, login: false, installText: "Install Ollama");
            else if (r.Action == "pull") Banner(r.Problem, install: true, login: false, installText: "Download model");
            else if (r.Action == "key") Banner(r.Problem, install: false, login: true, loginText: "API key...", pay: true);
            else Banner(r.Problem, install: false, login: false);
            _status.Text = !_ready ? "" : api.Choice.Local ? api.Choice.Label.Replace(" (local)", "") + ", on this computer" : api.Choice.Label + ", billed by OpenAI to your key";
            UpdateState();
            if (_ready) _input.Focus();
        }

        void Banner(string text, bool install, bool login, string installText = "Install Claude Code", string loginText = "Sign in", bool pay = false)
        {
            _bannerText.Text = text;
            _install.Content = installText;
            _login.Content = loginText;
            _install.Visibility = install ? Visibility.Visible : Visibility.Collapsed;
            _login.Visibility = login ? Visibility.Visible : Visibility.Collapsed;
            _payPerUse.Visibility = pay ? Visibility.Visible : Visibility.Collapsed;
            if (pay) { try { _payPerUse.IsChecked = Preferences.PayPerUse; } catch { } }
            _banner.Visibility = Visibility.Visible;
        }

        void ShowKeyNote(string src)
        {
            _keyNote.Text = "ANTHROPIC_API_KEY is set: Claude Code uses that API key (billed by the API), not your Claude subscription. Remove the variable to use your subscription.";
            _keyNote.Visibility = Visibility.Visible;
        }

        static void Run(string command)
        {
            try { Cli.Console(command); }
            catch (Exception e) { CoreHost.Current.Say("\n--> Unable to open a console: " + e.Message); }
        }

        void OpenDocs()
        {
            try { View.OpenDocs(); }
            catch (Exception e) { CoreHost.Current.Say("\n--> Unable to open the docs: " + e.Message); }
        }

        // The menu of the palette: the on/off choices of the host (Allow Lisp), each with its
        // note, checked as they are now.
        void Menu(Button at)
        {
            var m = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            List<Toggle> toggles;
            try { toggles = View.Toggles() ?? new List<Toggle>(); } catch { toggles = new List<Toggle>(); }
            foreach (var t in toggles)
            {
                bool on = false;
                try { on = t.Get(); } catch { }
                var item = new MenuItem { Header = t.Label, IsCheckable = true, IsChecked = on, ToolTip = t.Note };
                var tg = t;
                item.Click += (s, e) =>
                {
                    try { tg.Set(item.IsChecked); }
                    catch (Exception ex) { Error(ex.Message); }
                };
                m.Items.Add(item);
            }
            if (ModelCatalog.ShowPreview)
            {
                if (m.Items.Count > 0) m.Items.Add(new Separator());
                var key = new MenuItem { Header = "OpenAI API key...", ToolTip = "Kept encrypted on this computer, used only for GPT." };
                key.Click += (s, e) => KeyWindow();
                m.Items.Add(key);
                bool pay = false;
                try { pay = Preferences.PayPerUse; } catch { }
                var payItem = new MenuItem { Header = "Allow pay-per-use billing", IsCheckable = true, IsChecked = pay, ToolTip = "GPT runs on your OpenAI API key: OpenAI bills each use to it. Off: GPT is refused." };
                payItem.Click += (s, e) => { SetPayPerUse(payItem.IsChecked); if (Chat == _api) Check(true); };
                m.Items.Add(payItem);
            }
            if (m.Items.Count == 0) m.Items.Add(new MenuItem { Header = "No settings", IsEnabled = false });
            m.IsOpen = true;
        }

        // ---- conversation -----------------------------------------------------------

        // A question sent by the host (a button of its ribbon), shown and sent as if typed: at
        // once when it can, else once Claude Code is ready or the answer running ends.
        public void Ask(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _asked = text.Trim();
            if (_ready && !Chat.Busy) SendPending();
            else _status.Text = _ready ? "Sent once this answer ends..." : _status.Text;
        }

        void SendPending()
        {
            if (_asked == null || !_ready || Chat.Busy) return;
            _input.Text = _asked;
            _asked = null;
            Send();
        }

        void Send()
        {
            var text = _input.Text.Trim();
            if (text == "" || !_ready || Chat.Busy) return;
            if (_list.Children.Count == 1 && _list.Children[0] is FrameworkElement w && (string)w.Tag == "welcome") _list.Children.Clear();
            _list.Children.Add(Bubble(text, user: true));
            _input.Clear();
            try
            {
                Chat.Send(text);
                _status.Text = "Thinking...";
            }
            catch (Exception e)
            {
                Error((Chat == _claude ? "Unable to start Claude Code: " : "Unable to reach the model: ") + e.Message);
            }
            UpdateState();
            End();
        }

        void OnDelta(string t)
        {
            if (_cur == null)
            {
                _cur = new StackPanel();
                _curText.Clear();
                _list.Children.Add(Frame(_cur, user: false));
            }
            _curText.Append(t);
            _cur.Children.Clear();
            _cur.Children.Add(Para(_curText.ToString(), false));
            _status.Text = "Writing...";
            End();
        }

        void OnMessage(string t)
        {
            if (_cur == null)
            {
                _cur = new StackPanel();
                _list.Children.Add(Frame(_cur, user: false));
            }
            Render(_cur, t);
            _cur = null;
            End();
        }

        void OnTurnEnd(string err, bool login)
        {
            _cur = null;
            _status.Text = "";
            if (err != null)
            {
                Error(err);
                if (login && Chat == _claude) { _ready = false; Banner("Sign in to Claude Code with your Claude account, then Check again.", install: false, login: true); }
                else if (login || (Chat == _api && _api.Choice.Local)) { _ready = false; Check(true); }
            }
            UpdateState();
            End();
            SendPending();
        }

        void Error(string msg)
        {
            var t = new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.ErrorText");
            _list.Children.Add(t);
        }

        void NewChat()
        {
            Refuse();
            Chat.Reset();
            _cur = null;
            _list.Children.Clear();
            Welcome();
            UpdateState();
        }

        void ModelChanged()
        {
            if (_quiet || _model.SelectedIndex < 0) return;
            var m = Choice;
            try { Preferences.Model = m; } catch { }
            bool claude = m.Provider == Provider.Claude;
            if (claude && Chat == _claude)
            {
                _claude.Model = m.Name;
                // an idle process ends: the next message starts the same conversation on this model
                if (!Chat.Busy) Chat.Stop();
                return;
            }
            if (!claude && Chat == _api)
            {
                // the same conversation goes on with the other model
                if (Chat.Busy) { Select(_api.Choice); return; }
                _api.Model = m.Id;
                _ready = false;
                Check(true);
                return;
            }
            // from Claude to another model, or back: a new chat
            Refuse();
            Chat.Stop();
            Use(m);
            Chat.Reset();
            _cur = null;
            _list.Children.Clear();
            Welcome();
            _ready = false;
            _keyNote.Visibility = Visibility.Collapsed;
            UpdateState();
            Check(true);
        }

        void Welcome()
        {
            var p = new StackPanel { Tag = "welcome" };
            var t = new TextBlock
            {
                Text = View.Welcome,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
            p.Children.Add(t);
            // the last conversation, to go on with it:
            var last = Core.Chat.Last();
            if (last != null)
            {
                var resume = new Button { Content = "Resume last chat", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                var first = ((JsonText.Get(last, "messages") as List<object>) ?? new List<object>()).Select(x => JsonText.Text(x, "text")).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "";
                if (first.Length > 80) first = first.Substring(0, 80) + "...";
                var what = new TextBlock { Text = JsonText.Text(last, "saved") + ": " + first, TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };
                what.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
                resume.Click += (s, e) => ResumeLast(last);
                p.Children.Add(resume);
                p.Children.Add(what);
            }
            _list.Children.Add(p);
        }

        void ResumeLast(Dictionary<string, object> last)
        {
            if (Chat.Busy) return;
            Refuse();
            // the model of that chat, when it is still offered (a chat of an API goes on with a
            // model of an API, Claude Code could not resume it)
            var id = JsonText.Text(last, "model") ?? "";
            bool api = JsonText.Text(last, "session") == "api";
            var m = ModelCatalog.Find(id) ?? ModelCatalog.Find("claude:" + id);
            if (m == null || !_models.Contains(m))
                m = api ? _models.FirstOrDefault(x => x.Provider != Provider.Claude) : _models.FirstOrDefault(x => x.Provider == Provider.Claude);
            if (m == null) return;
            var before = Chat;
            Use(m);
            if (Chat != before) before.Stop();
            if (Chat != before || api) { _ready = false; Check(true); }
            Select(m);
            try { Preferences.Model = m; } catch { }
            Chat.Resume(last);
            _cur = null;
            _list.Children.Clear();
            foreach (var kv in Chat.Transcript) _list.Children.Add(Bubble(kv.Value, user: kv.Key == "user"));
            _status.Text = "The last chat goes on.";
            UpdateState();
            End();
        }

        void UpdateState()
        {
            bool busy = Chat.Busy;
            _send.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
            _stop.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _send.IsEnabled = _ready;
            _input.IsEnabled = _ready;
        }

        void End() => _scroll.ScrollToEnd();

        // ---- the drawing ------------------------------------------------------------

        // What the palette says while a tool runs: its Activity (Reading the layers...), else
        // its name.
        static string Activity(string name)
        {
            try { return CoreHost.Current.Tools().FirstOrDefault(t => t.Name == name)?.Activity ?? name; }
            catch { return name; }
        }

        void OnToolUse(string name)
        {
            _cur = null;
            var t = new TextBlock
            {
                Text = Activity(name) + "...",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 2),
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
            _list.Children.Add(t);
            _status.Text = t.Text;
            End();
        }

        // The approval card: answer is called once, with "allow", "always" or "deny".
        public void ShowCard(Card c, Action<string> answer)
        {
            _cur = null;
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = c.Title, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            var where = new TextBlock { Text = c.Where, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
            where.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
            p.Children.Add(where);
            // an agent outside the application (Clients.cs): who asks, its folder
            if (!string.IsNullOrEmpty(c.Client) && c.Tool != "connect")
            {
                var who = new TextBlock { Text = "Asked by " + c.Client, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                who.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
                p.Children.Add(who);
            }
            if (!string.IsNullOrEmpty(c.Code)) p.Children.Add(Code(c.Code));
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var allow = new Button { Content = c.Tool == "connect" ? "Connect" : "Allow", MinWidth = 64, Margin = new Thickness(0, 0, 6, 0) };
            var always = new Button { Content = string.IsNullOrEmpty(c.Client) ? "Allow for this chat" : "Allow for this session", Margin = new Thickness(0, 0, 6, 0) };
            var deny = new Button { Content = "Deny", MinWidth = 64 };
            row.Children.Add(allow);
            if (c.AllowAlways) row.Children.Add(always);
            row.Children.Add(deny);
            p.Children.Add(row);
            var card = new Border { Child = p, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 6, 0, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "Dyl.Surface");
            card.SetResourceReference(Border.BorderBrushProperty, "Dyl.Border");
            bool answered = false;
            Action<string> done = null;
            done = a =>
            {
                if (answered) return;
                answered = true;
                _pending.Remove(done);
                p.Children.Remove(row);
                var r = new TextBlock
                {
                    Text = a == "deny" ? "Denied." : a == "always" ? (string.IsNullOrEmpty(c.Client) ? "Allowed for this chat." : "Allowed for this session.")
                        : a == "expired" ? "Not answered: refused." : c.Tool == "connect" ? "Connected." : "Allowed.",
                    Margin = new Thickness(0, 2, 0, 0),
                };
                r.SetResourceReference(TextBlock.ForegroundProperty, "Dyl.Muted");
                p.Children.Add(r);
                _status.Text = a == "deny" || a == "expired" || c.Tool == "connect" ? "" : "Changing the drawing...";
                answer(a == "expired" ? "deny" : a);
            };
            allow.Click += (s, e) => done("allow");
            always.Click += (s, e) => done("always");
            deny.Click += (s, e) => done("deny");
            _pending.Add(done);
            _list.Children.Add(card);
            _status.Text = "Waiting for your answer...";
            End();
            allow.Focus();
        }

        // The cards still waiting are refused: Stop, New chat, or the time is up.
        void Refuse()
        {
            foreach (var d in _pending.ToList()) d("deny");
        }

        public void Expire()
        {
            foreach (var d in _pending.ToList()) d("expired");
        }

        // ---- messages ---------------------------------------------------------------

        UIElement Bubble(string text, bool user)
        {
            var p = new StackPanel();
            Render(p, text);
            return Frame(p, user);
        }

        static UIElement Frame(StackPanel content, bool user)
        {
            var b = new Border
            {
                Child = content,
                Padding = user ? new Thickness(8, 6, 8, 6) : new Thickness(0, 4, 0, 4),
                Margin = user ? new Thickness(32, 8, 0, 4) : new Thickness(0, 4, 0, 4),
                CornerRadius = new CornerRadius(6),
            };
            if (user) b.SetResourceReference(Border.BackgroundProperty, "Dyl.Surface");
            return b;
        }

        // Markdown, simply: code blocks (```) in a fixed font, headings in bold, the **
        // and the ` of the text dropped.
        static void Render(StackPanel p, string md)
        {
            p.Children.Clear();
            var lines = md.Replace("\r\n", "\n").Split('\n');
            var para = new StringBuilder();
            var code = new StringBuilder();
            bool inCode = false;
            void Flush()
            {
                var s = para.ToString().Trim('\n');
                if (s.Trim() != "") p.Children.Add(Para(s, false));
                para.Clear();
            }
            foreach (var raw in lines)
            {
                if (raw.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    if (inCode) { p.Children.Add(Code(code.ToString().TrimEnd('\n'))); code.Clear(); }
                    else Flush();
                    inCode = !inCode;
                    continue;
                }
                if (inCode) { code.Append(raw).Append('\n'); continue; }
                var h = raw.TrimStart();
                if (h.StartsWith("#", StringComparison.Ordinal))
                {
                    Flush();
                    p.Children.Add(Para(Clean(h.TrimStart('#').Trim()), true));
                    continue;
                }
                if (raw.Trim() == "") { Flush(); continue; }
                para.Append(Clean(raw)).Append('\n');
            }
            if (inCode) p.Children.Add(Code(code.ToString().TrimEnd('\n')));
            Flush();
        }

        static string Clean(string s) => s.Replace("**", "").Replace("`", "");

        // A text that can be selected and copied: a TextBox without the look of a box.
        static TextBox Para(string text, bool bold)
        {
            var t = new TextBox
            {
                Style = new Style(typeof(TextBox)),
                Text = text,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 2, 0, 4),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            };
            t.SetResourceReference(ForegroundProperty, "Dyl.Text");
            t.SetResourceReference(TextBox.CaretBrushProperty, "Dyl.Text");
            return t;
        }

        static UIElement Code(string text)
        {
            var t = Para(text, false);
            t.FontFamily = new FontFamily("Consolas");
            t.TextWrapping = TextWrapping.NoWrap;
            t.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            t.Margin = new Thickness(0);
            var b = new Border { Child = t, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 6), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
            b.SetResourceReference(Border.BackgroundProperty, "Dyl.Surface");
            b.SetResourceReference(Border.BorderBrushProperty, "Dyl.Border");
            return b;
        }
    }
}
