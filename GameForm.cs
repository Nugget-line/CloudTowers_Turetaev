using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CloudTowers
{
    // Окно игры: рисует сцены и принимает ввод (клавиатура и мышь)
    public class GameForm : Form
    {
        private class Btn
        {
            public string Label;
            public int Key;
            public Rectangle Rect;
        }

        private const int W = 800;
        private const int H = 600;

        private readonly Game game = new Game();
        private readonly Timer timer = new Timer();
        private readonly float[] cloudX = new float[8];
        private readonly float[] cloudY = new float[8];
        private readonly float[] cloudS = new float[8];
        private readonly float[] cloudV = new float[8];

        private readonly Font fTitle = new Font("Consolas", 40f, FontStyle.Bold);
        private readonly Font fBig = new Font("Consolas", 22f, FontStyle.Bold);
        private readonly Font fMed = new Font("Consolas", 16f, FontStyle.Bold);
        private readonly Font fSmall = new Font("Consolas", 12f, FontStyle.Bold);
        private readonly Font fTiny = new Font("Consolas", 10f, FontStyle.Bold);

        private readonly StringFormat center = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        private int frame;

        // Плавность (отзывы Кайсара и Димаша)
        private float shownHeroHp = -1f;
        private float shownEnemyHp = -1f;
        private Enemy lastEnemy;
        private float fade;
        private float enemySlide;
        private readonly Random shakeRnd = new Random();
        private int selected;
        private int shown;
        private string lastMsg = "";
        private Scene lastScreen = Scene.Auth;
        private bool lastHasMsg;

        public GameForm()
        {
            Text = "Башни в облаках " + Game.Version;
            ClientSize = new Size(W, H);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;

            var r = new Random(7);
            for (int i = 0; i < cloudX.Length; i++)
            {
                cloudX[i] = r.Next(0, W);
                cloudY[i] = r.Next(20, 280);
                cloudS[i] = 0.6f + (float)r.NextDouble() * 0.9f;
                cloudV[i] = 0.2f + (float)r.NextDouble() * 0.6f;
            }

            timer.Interval = 33;
            timer.Tick += OnTick;
            timer.Start();
        }

        // Закрытие окна посреди партии записывается как выход
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            game.ExitGame();
            base.OnFormClosing(e);
        }

        // ---------- Обновление ----------

        private void OnTick(object sender, EventArgs e)
        {
            frame++;
            game.Tick();

            if (game.ExitRequested)
            {
                timer.Stop();
                Close();
                return;
            }

            for (int i = 0; i < cloudX.Length; i++)
            {
                cloudX[i] += cloudV[i];
                if (cloudX[i] > W + 40) cloudX[i] = -160 * cloudS[i];
            }

            // Плавность: полоски HP догоняют значение, экран проявляется, житель выезжает
            if (game.Scene != lastScreen) fade = 1f;
            shownHeroHp = Approach(shownHeroHp, game.Hero.Hp);
            if (game.Enemy != lastEnemy)
            {
                lastEnemy = game.Enemy;
                shownEnemyHp = game.Enemy != null ? game.Enemy.Hp : -1f;
                enemySlide = game.Enemy != null ? 1f : 0f;
            }
            else if (game.Enemy != null)
            {
                shownEnemyHp = Approach(shownEnemyHp, game.Enemy.Hp);
            }
            if (fade > 0f) fade = Math.Max(0f, fade - 0.1f);
            enemySlide = enemySlide < 0.01f ? 0f : enemySlide * 0.8f;

            // Сброс выбора кнопки при смене экрана или фазы боя
            if (game.Scene != lastScreen || game.HasMessage != lastHasMsg)
            {
                selected = 0;
                lastScreen = game.Scene;
                lastHasMsg = game.HasMessage;
            }

            // Эффект печатающегося текста
            string msg = game.CurrentMessage;
            if (msg != lastMsg)
            {
                lastMsg = msg;
                shown = 0;
            }
            if (shown < msg.Length) shown = Math.Min(msg.Length, shown + 2);

            Invalidate();
        }

        private static float Approach(float current, float target)
        {
            if (current < 0f) return target;
            float diff = target - current;
            if (Math.Abs(diff) < 0.6f) return target;
            return current + diff * 0.22f;
        }

        // ---------- Ввод ----------

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            bool typing = game.IsTextInput;
            HandleKey(e.KeyCode);
            // Чтобы клавиша, открывшая форму (1 или 2), не напечаталась в поле логина
            if (!typing) e.SuppressKeyPress = true;
        }

        // Стрелки форма перехватывает сама (для переключения фокуса), поэтому ловим их здесь
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down)
            {
                HandleKey(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void HandleKey(Keys code)
        {
            if (game.IsTextInput)
            {
                if (code == Keys.Enter) game.ConfirmField();
                else if (code == Keys.Back) game.Backspace();
                else if (code == Keys.Escape) game.CancelForm();
                return;
            }

            List<Btn> btns = GetButtons();

            if (code == Keys.Enter || code == Keys.Space || code == Keys.Z)
            {
                if (game.HasMessage) AdvanceMessage();
                else if (btns.Count > 0) game.Command(btns[Math.Min(selected, btns.Count - 1)].Key);
            }
            else if (code == Keys.Left || code == Keys.Up)
            {
                if (btns.Count > 0) selected = (selected + btns.Count - 1) % btns.Count;
            }
            else if (code == Keys.Right || code == Keys.Down)
            {
                if (btns.Count > 0) selected = (selected + 1) % btns.Count;
            }
            else
            {
                int n = ReadDigit(code, 0, 7);
                if (n >= 0 && !game.HasMessage) game.Command(n);
            }
        }

        // Возвращает цифру нажатой клавиши (верхний ряд или NumPad), если она от min до max, иначе -1
        private static int ReadDigit(Keys code, int min, int max)
        {
            int n = -1;
            if (code >= Keys.D0 && code <= Keys.D9) n = code - Keys.D0;
            else if (code >= Keys.NumPad0 && code <= Keys.NumPad9) n = code - Keys.NumPad0;
            return n >= min && n <= max ? n : -1;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (game.IsTextInput && !char.IsControl(e.KeyChar))
                game.TypeChar(e.KeyChar);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (game.HasMessage) return;
            List<Btn> btns = GetButtons();
            for (int i = 0; i < btns.Count; i++)
                if (btns[i].Rect.Contains(e.Location)) selected = i;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (game.HasMessage)
            {
                AdvanceMessage();
                return;
            }
            foreach (Btn b in GetButtons())
                if (b.Rect.Contains(e.Location)) game.Command(b.Key);
        }

        private void AdvanceMessage()
        {
            if (shown < game.CurrentMessage.Length) shown = game.CurrentMessage.Length;
            else game.Advance();
        }

        // ---------- Кнопки ----------

        private List<Btn> GetButtons()
        {
            var list = new List<Btn>();
            switch (game.Scene)
            {
                case Scene.Auth:
                    list.Add(new Btn { Label = "1  Вход", Key = 1 });
                    list.Add(new Btn { Label = "2  Регистрация", Key = 2 });
                    list.Add(new Btn { Label = "0  Выход", Key = 0 });
                    LayoutColumn(list);
                    break;

                case Scene.Login:
                case Scene.Register:
                    list.Add(new Btn { Label = "Enter  Далее", Key = 1, Rect = new Rectangle(180, 500, 210, 44) });
                    list.Add(new Btn { Label = "Esc  Назад", Key = 0, Rect = new Rectangle(410, 500, 210, 44) });
                    break;

                case Scene.Menu:
                    list.Add(new Btn { Label = "1  Новая игра", Key = 1 });
                    list.Add(new Btn { Label = "2  Рекорды", Key = 2 });
                    list.Add(new Btn { Label = "3  Моя статистика", Key = 3 });
                    if (game.HasSave) list.Add(new Btn { Label = "4  Продолжить", Key = 4 });
                    list.Add(new Btn { Label = "5  Достижения", Key = 5 });
                    list.Add(new Btn { Label = "0  Выход", Key = 0 });
                    LayoutColumn(list);
                    break;

                case Scene.Records:
                case Scene.Stats:
                case Scene.Result:
                case Scene.Achievements:
                    list.Add(new Btn { Label = "0  В меню", Key = 0, Rect = new Rectangle(300, 510, 200, 48) });
                    break;

                case Scene.Building:
                    list.Add(new Btn { Label = "1 Дальше", Key = 1 });
                    list.Add(new Btn { Label = "2 Магазин", Key = 2 });
                    list.Add(new Btn { Label = "4 Пирог", Key = 4 });
                    list.Add(new Btn { Label = "5 Торт", Key = 5 });
                    list.Add(new Btn { Label = "6 Эликсир", Key = 6 });
                    list.Add(new Btn { Label = "0 В меню", Key = 0 });
                    LayoutRow(list);
                    break;

                case Scene.Battle:
                    if (!game.HasMessage)
                    {
                        list.Add(new Btn { Label = "1 Атака", Key = 1 });
                        list.Add(new Btn { Label = "2 Говорить", Key = 2 });
                        list.Add(new Btn { Label = "3 Пощада", Key = 3 });
                        list.Add(new Btn { Label = "4 Пирог", Key = 4 });
                        list.Add(new Btn { Label = "5 Торт", Key = 5 });
                        list.Add(new Btn { Label = "6 Эликсир", Key = 6 });
                        list.Add(new Btn
                        {
                            Label = game.HeavyCooldown > 0 ? "7 Жди " + game.HeavyCooldown : "7 Мощный",
                            Key = 7
                        });
                        LayoutRow(list);
                    }
                    break;

                case Scene.Buff:
                    for (int i = 0; i < game.BuffOptions.Count; i++)
                        list.Add(new Btn { Label = (i + 1) + " " + BuffShort(game.BuffOptions[i].Code), Key = i + 1 });
                    LayoutRow(list);
                    break;

                case Scene.Shop:
                    for (int i = 0; i < game.ShopItems.Count; i++)
                        list.Add(new Btn
                        {
                            Label = (i + 1) + " " + ShortName(game.ShopItems[i].Code) + " (" + game.ShopItems[i].Price + ")",
                            Key = i + 1
                        });
                    list.Add(new Btn { Label = "0 Назад", Key = 0 });
                    LayoutRow(list);
                    break;

                case Scene.Fork:
                    for (int i = 0; i < game.ForkOptions.Count; i++)
                        list.Add(new Btn { Label = (i + 1) + " " + Game.PathNames[i], Key = i + 1 });
                    list.Add(new Btn { Label = "0 Назад", Key = 0 });
                    LayoutRow(list);
                    break;
            }
            return list;
        }

        private static string BuffShort(string code)
        {
            if (code == "power") return "Сила";
            if (code == "shield") return "Щит";
            if (code == "regen") return "Ветер";
            if (code == "luck") return "Удача";
            return code;
        }

        private static string ShortName(string code)
        {
            if (code == "pie") return "Пирог";
            if (code == "cake") return "Торт";
            return "Эликсир";
        }

        private static void LayoutColumn(List<Btn> list)
        {
            for (int i = 0; i < list.Count; i++)
                list[i].Rect = new Rectangle(220, 272 + i * 40, 360, 34);
        }

        private static void LayoutRow(List<Btn> list)
        {
            int gap = list.Count > 6 ? 8 : 12;
            int w = (700 - gap * (list.Count - 1)) / list.Count;
            for (int i = 0; i < list.Count; i++)
                list[i].Rect = new Rectangle(50 + i * (w + gap), 480, w, 44);
        }

        // ---------- Рисование ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            if (game.Shake > 0) g.TranslateTransform(shakeRnd.Next(-5, 6), shakeRnd.Next(-5, 6));

            switch (game.Scene)
            {
                case Scene.Auth:
                case Scene.Menu: DrawMenu(g); break;
                case Scene.Login:
                case Scene.Register: DrawForm(g); break;
                case Scene.Records: DrawRecords(g); break;
                case Scene.Stats: DrawStats(g); break;
                case Scene.Result: DrawResult(g); break;
                case Scene.Achievements: DrawAchievements(g); break;
                default: DrawPlay(g); break;
            }
            g.ResetTransform();
            DrawFade(g);
            DrawToast(g);
        }

        private bool Storm
        {
            get
            {
                return (game.Scene == Scene.Building || game.Scene == Scene.Fork || game.Scene == Scene.Battle || game.Scene == Scene.Shop
                        || game.Scene == Scene.Story || game.Scene == Scene.Buff)
                       && game.Building == 1;
            }
        }

        private void DrawSky(Graphics g, int bottom)
        {
            bool storm = Storm;
            Color top = storm ? Color.FromArgb(35, 25, 65) : Color.FromArgb(80, 160, 235);
            Color bot = storm ? Color.FromArgb(120, 105, 165) : Color.FromArgb(235, 246, 255);
            using (var br = new LinearGradientBrush(new Rectangle(0, 0, W, bottom), top, bot, 90f))
                g.FillRectangle(br, 0, 0, W, bottom);

            if (!storm) DrawSun(g);

            // Дальние башни
            Color far = storm ? Color.FromArgb(60, 50, 95) : Color.FromArgb(190, 215, 245);
            DrawTower(g, 40, bottom - 190, 80, 190, far, false);
            DrawTower(g, 140, bottom - 250, 70, 250, far, false);
            DrawTower(g, 590, bottom - 220, 90, 220, far, false);
            DrawTower(g, 700, bottom - 170, 70, 170, far, false);

            // Облака
            Color cc = storm ? Color.FromArgb(150, 140, 185) : Color.White;
            for (int i = 0; i < cloudX.Length; i++)
                if (cloudY[i] < bottom - 60) DrawCloud(g, cloudX[i], cloudY[i], cloudS[i], cc);

            // Облачный пол
            for (int x = -40; x < W + 40; x += 90)
                DrawCloud(g, x, bottom - 45 + (x / 90 % 2) * 8, 1.1f, cc);

            if (storm) DrawRain(g, bottom);
            else DrawWind(g, bottom);
            if (storm && frame % 140 < 7) DrawBolt(g, bottom);

            // Вспышка молнии в грозовой башне
            if (storm && frame % 140 < 3)
                using (var fl = new SolidBrush(Color.FromArgb(110, Color.White)))
                    g.FillRectangle(fl, 0, 0, W, bottom);
        }

        private void DrawSun(Graphics g)
        {
            float pulse = (float)Math.Sin(frame * 0.05) * 3f;
            float[] radii = { 62f, 46f, 34f };
            int[] alphas = { 35, 55, 90 };
            for (int i = 0; i < 3; i++)
            {
                float r = radii[i] + pulse;
                using (var b = new SolidBrush(Color.FromArgb(alphas[i], 255, 245, 170)))
                    g.FillEllipse(b, 640 - r, 58 - r, 2 * r, 2 * r);
            }
            using (var core = new SolidBrush(Color.FromArgb(255, 245, 160)))
                g.FillEllipse(core, 616, 34, 48, 48);
        }

        private void DrawWind(Graphics g, int bottom)
        {
            using (var p = new Pen(Color.FromArgb(70, 255, 255, 255), 2))
                for (int i = 0; i < 6; i++)
                {
                    float x = (frame * (2 + i % 3) + i * 170) % (W + 200) - 100;
                    float y = 50 + (i * 41) % 200;
                    if (y < bottom - 70) g.DrawLine(p, x, y, x + 60 + i * 6, y);
                }
        }

        private void DrawRain(Graphics g, int bottom)
        {
            using (var p = new Pen(Color.FromArgb(110, 190, 210, 255), 2))
                for (int i = 0; i < 45; i++)
                {
                    float x = (i * 53 + frame * 5) % (W + 40) - 20;
                    float y = (i * 37 + frame * 15) % bottom;
                    g.DrawLine(p, x, y, x - 5, y + 16);
                }
        }

        private void DrawBolt(Graphics g, int bottom)
        {
            int seed = frame / 140;
            float x = 100 + (seed * 197) % 600;
            var pts = new PointF[7];
            for (int i = 0; i < 7; i++)
            {
                float dx = (i % 2 == 0 ? -14f : 14f) * ((i * 7 + seed) % 3 == 0 ? 1.6f : 1f);
                pts[i] = new PointF(x + dx, i * (bottom - 60) / 6f);
            }
            using (var glow = new Pen(Color.FromArgb(120, Color.LightYellow), 9))
                g.DrawLines(glow, pts);
            using (var core = new Pen(Color.White, 3))
                g.DrawLines(core, pts);
        }

        private static void DrawCloud(Graphics g, float x, float y, float s, Color c)
        {
            using (var b = new SolidBrush(c))
            {
                g.FillEllipse(b, x, y + 14 * s, 130 * s, 40 * s);
                g.FillEllipse(b, x + 18 * s, y - 4 * s, 62 * s, 52 * s);
                g.FillEllipse(b, x + 55 * s, y + 2 * s, 58 * s, 46 * s);
            }
        }

        private static void DrawTower(Graphics g, int x, int y, int w, int h, Color body, bool windowsLit)
        {
            using (var b = new SolidBrush(body))
                g.FillRectangle(b, x, y, w, h);
            using (var p = new Pen(Color.FromArgb(60, 0, 0, 0), 2))
                g.DrawRectangle(p, x, y, w, h);
            using (var p = new Pen(Color.FromArgb(120, 120, 130), 3))
                g.DrawLine(p, x + w / 2, y, x + w / 2, y - 24);

            Color win = windowsLit ? Color.FromArgb(255, 225, 120) : Color.FromArgb(70, Color.White);
            using (var wb = new SolidBrush(win))
            {
                for (int wy = y + 14; wy < y + h - 30; wy += 30)
                    for (int wx = x + 12; wx < x + w - 18; wx += 28)
                        g.FillRectangle(wb, wx, wy, 14, 18);
            }
        }

        private void DrawPanelBottom(Graphics g)
        {
            g.FillRectangle(Brushes.Black, 0, 330, W, H - 330);
        }

        private void DrawBox(Graphics g, Rectangle r)
        {
            g.FillRectangle(Brushes.Black, r);
            using (var p = new Pen(Color.White, 4))
                g.DrawRectangle(p, r);
        }

        private void DrawButtons(Graphics g)
        {
            List<Btn> btns = GetButtons();
            for (int i = 0; i < btns.Count; i++)
            {
                bool sel = i == Math.Min(selected, btns.Count - 1);
                Color c = sel ? Color.Yellow : Color.FromArgb(255, 140, 0);
                using (var p = new Pen(c, 3))
                    g.DrawRectangle(p, btns[i].Rect);
                using (var b = new SolidBrush(c))
                {
                    var tr = new RectangleF(btns[i].Rect.X + (sel ? 14 : 0), btns[i].Rect.Y, btns[i].Rect.Width - (sel ? 14 : 0), btns[i].Rect.Height);
                    g.DrawString(btns[i].Label, btns.Count > 6 ? fTiny : btns.Count > 4 ? fSmall : fMed, b, tr, center);
                }
                if (sel) DrawHeart(g, btns[i].Rect.X + 10, btns[i].Rect.Y + btns[i].Rect.Height / 2 - 8, 16, Color.Red);
            }
        }

        private static void DrawHeart(Graphics g, float x, float y, float s, Color c)
        {
            using (var b = new SolidBrush(c))
            {
                g.FillEllipse(b, x, y, s / 2f + 1, s / 2f + 1);
                g.FillEllipse(b, x + s / 2f - 1, y, s / 2f + 1, s / 2f + 1);
                g.FillPolygon(b, new[]
                {
                    new PointF(x, y + s / 4f), new PointF(x + s, y + s / 4f), new PointF(x + s / 2f, y + s)
                });
            }
        }

        private void DrawStatus(Graphics g)
        {
            Hero h = game.Hero;
            g.DrawString("ГЕРОЙ", fSmall, Brushes.White, 50, 542);
            g.DrawString("HP", fSmall, Brushes.White, 125, 542);

            Color back = game.HeroHurt > 0 && game.HeroHurt % 4 < 2 ? Color.White : Color.Red;
            using (var bb = new SolidBrush(back))
                g.FillRectangle(bb, 155, 542, 100, 20);
            float hpShown = shownHeroHp < 0f ? h.Hp : shownHeroHp;
            int fill = Math.Max(0, Math.Min(100, (int)(100.0 * hpShown / h.MaxHp)));
            g.FillRectangle(Brushes.Yellow, 155, 542, fill, 20);
            g.DrawString(h.Hp + "/" + h.MaxHp, fSmall, Brushes.White, 262, 542);

            g.DrawString(AuthScreen.CurrentUserName, fSmall, Brushes.Yellow, 545, 542);
            g.DrawString("Раунд: " + game.Round, fSmall, Brushes.White, 345, 542);
            g.DrawString("Золото: " + h.Gold + "  Очки: " + h.Score + "  Пироги: " + h.Pies + "  Торты: " + h.Cakes + "  Эликсиры: " + h.Elixirs,
                fSmall, Brushes.White, 50, 568);

            List<string> codes = game.OwnedBuffCodes();
            if (codes.Count > 0)
            {
                var names = new List<string>();
                foreach (string code in codes) names.Add(BuffShort(code));
                g.DrawString("Баффы: " + string.Join(", ", names), fSmall, Brushes.Cyan, 590, 568);
            }
        }

        private void DrawPlay(Graphics g)
        {
            DrawSky(g, 330);
            DrawPanelBottom(g);

            Rectangle box = new Rectangle(50, 345, 700, 120);
            DrawBox(g, box);
            var textRect = new RectangleF(box.X + 16, box.Y + 12, box.Width - 32, box.Height - 24);

            // Название места
            g.DrawString(game.BuildingName, fSmall, Brushes.White, 10, 6);

            if (game.Scene == Scene.Building || game.Scene == Scene.Shop || game.Scene == Scene.Story || game.Scene == Scene.Buff)
            {
                Color body = Storm ? Color.FromArgb(80, 70, 115) : Color.FromArgb(245, 245, 252);
                DrawTower(g, 490, 60, 190, 270, body, true);
                using (var d = new SolidBrush(Color.FromArgb(110, 70, 40)))
                    g.FillRectangle(d, 560, 275, 50, 55);
                DrawHero(g, 220, 305, 1.6f);
            }

            if (game.Scene == Scene.Fork) DrawDoors(g, game.ForkOptions.Count);

            if (game.Scene == Scene.Battle && game.Enemy != null)
            {
                DrawEnemy(g, game.Enemy, 400 + (int)(enemySlide * 320), 305);
                DrawEnemyBar(g, game.Enemy);
            }

            string text;
            if (game.Scene == Scene.Shop) text = game.ShopInfo;
            else if (game.Scene == Scene.Building) text = game.Info;
            else if (game.Scene == Scene.Fork) text = game.ShowList();
            else if (game.Scene == Scene.Buff) text = game.ShowBuffs();
            else if (game.HasMessage) text = game.CurrentMessage.Substring(0, Math.Min(shown, game.CurrentMessage.Length));
            else text = game.BattlePrompt;
            g.DrawString(text, fMed, Brushes.White, textRect);

            DrawButtons(g);
            DrawStatus(g);
            DrawPopups(g);
        }

        // Всплывающие числа урона
        private void DrawPopups(Graphics g)
        {
            if (game.EnemyPopupTicks > 0)
            {
                float t = 1f - game.EnemyPopupTicks / (float)Game.PopupLen;
                int alpha = (int)(255 * Math.Min(1f, game.EnemyPopupTicks / 10f));
                DrawFloatText(g, game.EnemyPopup, 400, 105 - t * 40,
                    game.EnemyPopupCrit ? fBig : fMed, game.EnemyPopupCrit ? Color.OrangeRed : Color.White, alpha);
            }
            if (game.HeroPopupTicks > 0)
            {
                float t = 1f - game.HeroPopupTicks / (float)Game.PopupLen;
                int alpha = (int)(255 * Math.Min(1f, game.HeroPopupTicks / 10f));
                DrawFloatText(g, game.HeroPopup, 205, 528 - t * 30, fMed, Color.Red, alpha);
            }
        }

        private void DrawFloatText(Graphics g, string text, float x, float y, Font f, Color c, int alpha)
        {
            var r = new RectangleF(x - 150, y, 300, 40);
            using (var shadow = new SolidBrush(Color.FromArgb(alpha, Color.Black)))
                g.DrawString(text, f, shadow, new RectangleF(r.X + 2, r.Y + 2, r.Width, r.Height), center);
            using (var b = new SolidBrush(Color.FromArgb(alpha, c)))
                g.DrawString(text, f, b, r, center);
        }

        private void DrawFade(Graphics g)
        {
            if (fade <= 0f) return;
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * fade), 0, 0, 0)))
                g.FillRectangle(b, 0, 0, W, H);
        }

        private void DrawEnemyBar(Graphics g, Enemy en)
        {
            Brush nameBrush = en.CanBeSpared ? Brushes.Yellow : Brushes.White;
            var nameRect = new RectangleF(250, 14, 300, 28);
            g.DrawString(en.Name, fMed, nameBrush, nameRect, center);
            g.FillRectangle(Brushes.Red, 320, 48, 160, 12);
            float enemyHp = shownEnemyHp < 0f ? en.Hp : shownEnemyHp;
            g.FillRectangle(Brushes.LimeGreen, 320, 48, Math.Max(0, (int)(160.0 * enemyHp / en.MaxHp)), 12);
        }

        private void DrawMenu(Graphics g)
        {
            DrawSky(g, H);
            var shadow = new RectangleF(4, 84, W, 80);
            g.DrawString("БАШНИ В ОБЛАКАХ", fTitle, Brushes.DimGray, shadow, center);
            g.DrawString("БАШНИ В ОБЛАКАХ", fTitle, Brushes.White, new RectangleF(0, 80, W, 80), center);
            g.DrawString("CloudTowers " + Game.Version + " — текстовая RPG", fMed, Brushes.White, new RectangleF(0, 160, W, 30), center);
            DrawHero(g, 400, 260, 1.2f);

            var rect = new Rectangle(190, 266, 420, 250);
            using (var bb = new SolidBrush(Color.FromArgb(200, Color.Black)))
                g.FillRectangle(bb, rect);
            DrawButtons(g);

            string status = game.Scene == Scene.Menu ? "Игрок: " + AuthScreen.CurrentUserName : "";
            g.DrawString(status, fSmall, Brushes.Black, new RectangleF(0, 192, W, 22), center);
            g.DrawString(game.Notice, fSmall, Brushes.Black, new RectangleF(0, 519, W, 22), center);

            g.DrawString("Стрелки + Enter, цифры или мышь", fSmall, Brushes.Black, new RectangleF(0, 540, W, 24), center);
            g.DrawString("Абильмансур Туретаев, ПО 25-Z", fSmall, Brushes.Black, new RectangleF(0, 565, W, 24), center);
        }

        private void DrawRecords(Graphics g)
        {
            DrawSky(g, H);
            DrawBox(g, new Rectangle(100, 60, 600, 430));
            g.DrawString("ТАБЛИЦА РЕКОРДОВ", fBig, Brushes.Yellow, new RectangleF(100, 75, 600, 50), center);

            if (game.DataNote != "")
            {
                g.DrawString(game.DataNote, fMed, Brushes.White, new RectangleF(100, 200, 600, 40), center);
            }
            else
            {
                g.DrawString("№   Игрок", fMed, Brushes.Gray, 140, 140);
                g.DrawString("Лучший счёт", fMed, Brushes.Gray, 500, 140);
                for (int i = 0; i < game.TopPlayers.Count; i++)
                {
                    float y = 190 + i * 52;
                    g.DrawString((i + 1) + ".", fMed, Brushes.White, 140, y);
                    g.DrawString(game.TopPlayers[i].Name, fMed, Brushes.White, 188, y);
                    g.DrawString(game.TopPlayers[i].Best.ToString(), fMed, Brushes.Yellow, 500, y);
                }
            }
            DrawButtons(g);
        }

        private void DrawStats(Graphics g)
        {
            DrawSky(g, H);
            DrawBox(g, new Rectangle(100, 60, 600, 430));
            g.DrawString("МОЯ СТАТИСТИКА", fBig, Brushes.Yellow, new RectangleF(100, 75, 600, 50), center);

            if (game.DataNote != "")
            {
                g.DrawString(game.DataNote, fMed, Brushes.White, new RectangleF(100, 200, 600, 40), center);
            }
            else
            {
                string last = game.StatLast.HasValue ? game.StatLast.Value.ToString("dd.MM.yyyy HH:mm") : "-";
                string[] names = { "Игрок", "Всего партий", "Побед", "Лучший счёт", "Последняя игра" };
                string[] values =
                {
                    AuthScreen.CurrentUserName, game.StatGames.ToString(), game.StatWins.ToString(),
                    game.StatBest.ToString(), last
                };
                for (int i = 0; i < names.Length; i++)
                {
                    g.DrawString(names[i], fMed, Brushes.White, 140, 160 + i * 52);
                    g.DrawString(values[i], fMed, Brushes.Yellow, 400, 160 + i * 52);
                }
            }
            DrawButtons(g);
        }

        private void DrawForm(Graphics g)
        {
            DrawSky(g, H);
            DrawBox(g, new Rectangle(130, 80, 540, 400));
            bool register = game.Scene == Scene.Register;
            g.DrawString(register ? "РЕГИСТРАЦИЯ" : "ВХОД", fBig, Brushes.Yellow, new RectangleF(130, 95, 540, 50), center);

            DrawField(g, "Логин:", game.LoginText, 0, 160);
            DrawField(g, "Пароль:", new string('*', game.PasswordText.Length), 1, 245);
            if (register) DrawField(g, "Повторите пароль:", new string('*', game.RepeatText.Length), 2, 330);

            g.DrawString(game.Notice, fSmall, Brushes.OrangeRed, new RectangleF(130, 425, 540, 40), center);
            DrawButtons(g);
        }

        private void DrawField(Graphics g, string label, string value, int field, int y)
        {
            bool active = game.Field == field;
            g.DrawString(label, fMed, active ? Brushes.Yellow : Brushes.White, 170, y);
            using (var p = new Pen(active ? Color.Yellow : Color.Gray, 2))
                g.DrawRectangle(p, 170, y + 30, 460, 38);
            string cursor = active && frame % 30 < 15 ? "_" : "";
            g.DrawString(value + cursor, fMed, Brushes.White, 178, y + 37);
        }

        private void DrawResult(Graphics g)
        {
            DrawSky(g, H);
            DrawBox(g, new Rectangle(130, 110, 540, 360));

            Brush head = game.Won ? Brushes.LimeGreen : Brushes.Red;
            g.DrawString(game.Won ? "ПОБЕДА!" : "ПОРАЖЕНИЕ", fBig, head, new RectangleF(130, 120, 540, 44), center);

            string line = game.Won
                ? (game.GotPeaceBonus ? "Мирное прохождение! +50 очков." : "Ты прошёл все башни.")
                : "Герой упал с облаков.";
            g.DrawString(line, fMed, Brushes.White, new RectangleF(130, 168, 540, 30), center);
            g.DrawString(game.EndingTitle, fMed, Brushes.Gold, new RectangleF(130, 206, 540, 30), center);
            g.DrawString(game.Ending, fSmall, Brushes.White, new RectangleF(160, 240, 480, 80), center);
            g.DrawString("Очки: " + game.Hero.Score, fBig, Brushes.Yellow, new RectangleF(130, 325, 540, 40), center);
            g.DrawString(AuthScreen.CurrentUserName, fMed, Brushes.White, new RectangleF(130, 372, 540, 30), center);
            g.DrawString(game.SaveNote, fSmall, Brushes.White, new RectangleF(130, 415, 540, 30), center);
            DrawButtons(g);
        }

        // ---------- Достижения ----------

        private void DrawAchievements(Graphics g)
        {
            DrawSky(g, H);
            DrawBox(g, new Rectangle(60, 40, 680, 450));

            int earned = 0;
            foreach (var a in game.AchList)
                if (a.Earned) earned++;
            string head = "ДОСТИЖЕНИЯ" + (game.AchList.Count > 0 ? "  " + earned + "/" + game.AchList.Count : "");
            g.DrawString(head, fBig, Brushes.Yellow, new RectangleF(60, 52, 680, 46), center);

            if (game.DataNote != "")
                g.DrawString(game.DataNote, fMed, Brushes.White, new RectangleF(60, 200, 680, 40), center);

            for (int i = 0; i < game.AchList.Count; i++)
            {
                var a = game.AchList[i];
                float y = 108 + i * 52;
                DrawStar(g, 96, y + 18, 13, a.Earned ? Color.Gold : Color.FromArgb(90, 90, 90));
                g.DrawString(a.Title, fMed, a.Earned ? Brushes.Yellow : Brushes.Gray, 128, y);
                g.DrawString(a.Desc, fSmall, a.Earned ? Brushes.White : Brushes.DimGray, 128, y + 24);
            }
            DrawButtons(g);
        }

        // Уведомление о новом достижении: выезжает сверху, мерцает и звёзды искрятся
        private void DrawToast(Graphics g)
        {
            if (game.ToastTicks <= 0) return;

            int passed = Game.ToastLen - game.ToastTicks;
            float slide = Math.Min(1f, Math.Min(passed + 1, game.ToastTicks) / 12f);
            const int w = 440;
            const int h = 74;
            int x = (W - w) / 2;
            int y = (int)(-h + (h + 16) * slide);
            var rect = new Rectangle(x, y, w, h);

            int glowAlpha = 70 + (int)(60 * (1 + Math.Sin(frame * 0.35)));
            using (var glow = new Pen(Color.FromArgb(glowAlpha, Color.Gold), 10))
                g.DrawRectangle(glow, rect);
            g.FillRectangle(Brushes.Black, rect);
            using (var p = new Pen(Color.Gold, 3))
                g.DrawRectangle(p, rect);

            DrawStar(g, x + 40, y + h / 2f, 22f + (float)Math.Sin(frame * 0.3) * 3f, Color.Gold);
            g.DrawString("ДОСТИЖЕНИЕ ПОЛУЧЕНО!", fSmall, Brushes.Gold, x + 80, y + 10);
            g.DrawString(game.ToastTitle, fMed, Brushes.White, x + 80, y + 34);

            for (int i = 0; i < 8; i++)
            {
                float k = (float)Math.Abs(Math.Sin(frame * 0.25 + i * 0.9));
                float px = x + (i + 0.5f) * w / 8f;
                float py = i % 2 == 0 ? y - 4 : y + h + 4;
                DrawStar(g, px, py, 3f + 6f * k, Color.FromArgb(120 + (int)(135 * k), Color.Gold));
            }
        }

        private static void DrawStar(Graphics g, float cx, float cy, float r, Color c)
        {
            var pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double ang = -Math.PI / 2 + i * Math.PI / 5;
                float rad = i % 2 == 0 ? r : r * 0.45f;
                pts[i] = new PointF(cx + (float)(Math.Cos(ang) * rad), cy + (float)(Math.Sin(ang) * rad));
            }
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, pts);
        }

        // ---------- Спрайты (рисуются фигурами) ----------

        private void DrawHero(Graphics g, float cx, float by, float s)
        {
            float bob = (float)Math.Sin(frame * 0.1) * 2f;
            float ground = by;
            by += bob;
            float wave = (float)Math.Sin(frame * 0.15) * 4f * s;

            // тень на облаке
            using (var sh = new SolidBrush(Color.FromArgb(50, 0, 0, 0)))
                g.FillEllipse(sh, cx - 22 * s, ground - 3 * s, 44 * s, 8 * s);

            // плащ развевается
            using (var capeDark = new SolidBrush(Color.FromArgb(150, 25, 40)))
            using (var cape = new SolidBrush(Color.FromArgb(205, 45, 60)))
            {
                g.FillPolygon(capeDark, new[]
                {
                    new PointF(cx - 13 * s, by - 52 * s), new PointF(cx + 13 * s, by - 52 * s),
                    new PointF(cx + 26 * s + wave, by - 6 * s), new PointF(cx - 22 * s + wave, by - 6 * s)
                });
                g.FillPolygon(cape, new[]
                {
                    new PointF(cx - 11 * s, by - 52 * s), new PointF(cx + 11 * s, by - 52 * s),
                    new PointF(cx + 20 * s + wave, by - 10 * s), new PointF(cx - 18 * s + wave, by - 10 * s)
                });
            }

            // ноги и сапоги
            using (var legs = new SolidBrush(Color.FromArgb(50, 50, 80)))
            using (var boots = new SolidBrush(Color.FromArgb(90, 55, 30)))
            {
                g.FillRectangle(legs, cx - 10 * s, by - 22 * s, 8 * s, 14 * s);
                g.FillRectangle(legs, cx + 2 * s, by - 22 * s, 8 * s, 14 * s);
                g.FillRectangle(boots, cx - 11 * s, by - 9 * s, 10 * s, 9 * s);
                g.FillRectangle(boots, cx + 1 * s, by - 9 * s, 10 * s, 9 * s);
            }

            // туника, пояс и руки
            using (var body = new SolidBrush(Color.FromArgb(60, 100, 200)))
            using (var belt = new SolidBrush(Color.FromArgb(240, 200, 60)))
            using (var skin = new SolidBrush(Color.FromArgb(250, 210, 170)))
            {
                g.FillRectangle(body, cx - 12 * s, by - 52 * s, 24 * s, 32 * s);
                g.FillRectangle(belt, cx - 12 * s, by - 32 * s, 24 * s, 4 * s);
                g.FillRectangle(skin, cx - 18 * s, by - 48 * s, 6 * s, 18 * s);
                g.FillRectangle(skin, cx + 12 * s, by - 48 * s, 6 * s, 14 * s);
            }

            // меч в правой руке
            using (var blade = new SolidBrush(Color.FromArgb(215, 225, 240)))
            using (var gold = new SolidBrush(Color.Gold))
            using (var hilt = new SolidBrush(Color.FromArgb(110, 70, 40)))
            {
                g.FillPolygon(blade, new[]
                {
                    new PointF(cx + 21 * s, by - 88 * s), new PointF(cx + 25 * s, by - 42 * s), new PointF(cx + 17 * s, by - 42 * s)
                });
                g.FillRectangle(gold, cx + 14 * s, by - 42 * s, 14 * s, 3 * s);
                g.FillRectangle(hilt, cx + 19 * s, by - 39 * s, 4 * s, 8 * s);
            }

            // шарф с развевающимся хвостом
            using (var scarf = new SolidBrush(Color.FromArgb(255, 150, 40)))
            {
                g.FillRectangle(scarf, cx - 13 * s, by - 55 * s, 26 * s, 5 * s);
                g.FillPolygon(scarf, new[]
                {
                    new PointF(cx - 12 * s, by - 53 * s), new PointF(cx - 28 * s + wave * 1.5f, by - 46 * s),
                    new PointF(cx - 24 * s + wave * 1.5f, by - 41 * s), new PointF(cx - 8 * s, by - 50 * s)
                });
            }

            // голова
            using (var skin = new SolidBrush(Color.FromArgb(250, 210, 170)))
                g.FillEllipse(skin, cx - 14 * s, by - 82 * s, 28 * s, 28 * s);
            using (var hair = new SolidBrush(Color.FromArgb(110, 70, 40)))
            {
                g.FillPie(hair, cx - 15 * s, by - 84 * s, 30 * s, 30 * s, 180, 180);
                g.FillPolygon(hair, new[]
                {
                    new PointF(cx - 4 * s, by - 83 * s), new PointF(cx + 2 * s, by - 94 * s), new PointF(cx + 8 * s, by - 83 * s)
                });
            }

            // лицо: глаза, румянец, улыбка
            g.FillEllipse(Brushes.White, cx - 8 * s, by - 71 * s, 6 * s, 7 * s);
            g.FillEllipse(Brushes.White, cx + 2 * s, by - 71 * s, 6 * s, 7 * s);
            g.FillEllipse(Brushes.Black, cx - 6 * s, by - 69 * s, 3 * s, 4 * s);
            g.FillEllipse(Brushes.Black, cx + 4 * s, by - 69 * s, 3 * s, 4 * s);
            using (var cheek = new SolidBrush(Color.FromArgb(120, 255, 130, 130)))
            {
                g.FillEllipse(cheek, cx - 11 * s, by - 63 * s, 5 * s, 4 * s);
                g.FillEllipse(cheek, cx + 6 * s, by - 63 * s, 5 * s, 4 * s);
            }
            using (var smile = new Pen(Color.Black, Math.Max(1f, 1.5f * s / 1.6f)))
                g.DrawArc(smile, cx - 5 * s, by - 66 * s, 10 * s, 7 * s, 20, 140);
        }

        private void DrawEnemy(Graphics g, Enemy en, float cx, float by)
        {
            if (game.EnemyHurt > 0) cx += game.EnemyHurt % 2 == 0 ? 9 : -9;
            float bob = (float)Math.Sin(frame * 0.12) * 4f;
            using (var shadow = new SolidBrush(Color.FromArgb(45, 0, 0, 0)))
                g.FillEllipse(shadow, cx - 85, by - 8, 170, 16);
            by += bob;

            if (en.Kind == 0) DrawCat(g, cx, by, Color.FromArgb(250, 250, 255));
            else if (en.Kind == 1) DrawPigeon(g, cx, by, Color.FromArgb(150, 155, 175), Color.FromArgb(95, 100, 125), true);
            else if (en.Kind == 3) DrawCat(g, cx, by, Color.FromArgb(240, 150, 70));
            else if (en.Kind == 4) DrawPigeon(g, cx, by, Color.FromArgb(150, 110, 70), Color.FromArgb(100, 70, 45), false);
            else if (en.Kind == 5) DrawSlime(g, cx, by);
            else if (en.Kind == 6) DrawHare(g, cx, by);
            else if (en.Kind == 7) DrawJelly(g, cx, by);
            else if (en.Kind == 8) DrawStormOwl(g, cx, by);
            else if (en.Kind == 9) DrawHedgehog(g, cx, by);
            else DrawKing(g, cx, by);
        }

        private static void DrawCat(Graphics g, float cx, float by, Color fur)
        {
            using (var white = new SolidBrush(fur))
            using (var edge = new Pen(Color.FromArgb(150, 170, 200), 3))
            using (var pink = new SolidBrush(Color.FromArgb(255, 150, 170)))
            {
                g.FillEllipse(white, cx - 75, by - 110, 150, 95);
                g.DrawEllipse(edge, cx - 75, by - 110, 150, 95);
                var earL = new[] { new PointF(cx - 48, by - 150), new PointF(cx - 42, by - 198), new PointF(cx - 14, by - 165) };
                var earR = new[] { new PointF(cx + 48, by - 150), new PointF(cx + 42, by - 198), new PointF(cx + 14, by - 165) };
                g.FillPolygon(white, earL);
                g.FillPolygon(white, earR);
                g.FillEllipse(white, cx - 50, by - 175, 100, 75);
                g.DrawEllipse(edge, cx - 50, by - 175, 100, 75);
                g.FillEllipse(Brushes.Black, cx - 28, by - 150, 12, 18);
                g.FillEllipse(Brushes.Black, cx + 16, by - 150, 12, 18);
                g.FillEllipse(pink, cx - 6, by - 130, 12, 8);
                g.DrawLine(edge, cx - 55, by - 128, cx - 25, by - 126);
                g.DrawLine(edge, cx + 55, by - 128, cx + 25, by - 126);
                g.DrawArc(edge, cx - 85, by - 85, 40, 50, 100, 200);
            }
        }

        private static void DrawPigeon(Graphics g, float cx, float by, Color bodyColor, Color wingColor, bool bolt)
        {
            using (var gray = new SolidBrush(bodyColor))
            using (var dark = new SolidBrush(wingColor))
            using (var orange = new SolidBrush(Color.FromArgb(255, 160, 40)))
            using (var yellow = new SolidBrush(Color.Gold))
            using (var leg = new Pen(Color.FromArgb(255, 160, 40), 4))
            {
                g.DrawLine(leg, cx - 15, by - 40, cx - 15, by);
                g.DrawLine(leg, cx + 15, by - 40, cx + 15, by);
                g.FillEllipse(gray, cx - 70, by - 130, 140, 95);
                g.FillEllipse(dark, cx - 55, by - 115, 80, 50);
                g.FillEllipse(gray, cx + 25, by - 175, 55, 55);
                g.FillPolygon(orange, new[]
                {
                    new PointF(cx + 78, by - 152), new PointF(cx + 105, by - 143), new PointF(cx + 78, by - 134)
                });
                g.FillEllipse(Brushes.Black, cx + 52, by - 160, 9, 11);
                if (bolt) g.FillPolygon(yellow, new[]
                {
                    new PointF(cx + 22, by - 118), new PointF(cx + 40, by - 118), new PointF(cx + 30, by - 98),
                    new PointF(cx + 42, by - 98), new PointF(cx + 18, by - 66), new PointF(cx + 26, by - 96),
                    new PointF(cx + 14, by - 96)
                });
            }
        }

        private static void DrawSlime(Graphics g, float cx, float by)
        {
            using (var body = new SolidBrush(Color.FromArgb(120, 220, 170)))
            using (var edge = new Pen(Color.FromArgb(40, 140, 100), 3))
            {
                g.FillEllipse(body, cx - 75, by - 95, 150, 95);
                g.DrawEllipse(edge, cx - 75, by - 95, 150, 95);
                g.FillEllipse(body, cx - 40, by - 130, 80, 60);
                g.DrawEllipse(edge, cx - 40, by - 130, 80, 60);
                g.FillEllipse(Brushes.White, cx - 30, by - 100, 24, 28);
                g.FillEllipse(Brushes.White, cx + 6, by - 100, 24, 28);
                g.FillEllipse(Brushes.Black, cx - 22, by - 90, 10, 12);
                g.FillEllipse(Brushes.Black, cx + 14, by - 90, 10, 12);
                g.DrawArc(edge, cx - 20, by - 70, 40, 24, 20, 140);
            }
        }

        private static void DrawHare(Graphics g, float cx, float by)
        {
            using (var fur = new SolidBrush(Color.FromArgb(235, 240, 250)))
            using (var inner = new SolidBrush(Color.FromArgb(255, 170, 190)))
            using (var edge = new Pen(Color.FromArgb(150, 170, 200), 3))
            {
                g.FillEllipse(fur, cx - 60, by - 100, 120, 90);
                g.DrawEllipse(edge, cx - 60, by - 100, 120, 90);
                g.FillEllipse(fur, cx + 52, by - 70, 34, 30);
                g.DrawEllipse(edge, cx + 52, by - 70, 34, 30);
                g.FillEllipse(fur, cx - 34, by - 240, 22, 76);
                g.FillEllipse(fur, cx + 12, by - 240, 22, 76);
                g.DrawEllipse(edge, cx - 34, by - 240, 22, 76);
                g.DrawEllipse(edge, cx + 12, by - 240, 22, 76);
                g.FillEllipse(inner, cx - 29, by - 228, 12, 52);
                g.FillEllipse(inner, cx + 17, by - 228, 12, 52);
                g.FillEllipse(fur, cx - 38, by - 170, 76, 72);
                g.DrawEllipse(edge, cx - 38, by - 170, 76, 72);
                g.FillEllipse(Brushes.Black, cx - 22, by - 145, 10, 14);
                g.FillEllipse(Brushes.Black, cx + 12, by - 145, 10, 14);
                g.FillEllipse(inner, cx - 6, by - 124, 12, 8);
            }
        }

        private void DrawJelly(Graphics g, float cx, float by)
        {
            using (var bell = new SolidBrush(Color.FromArgb(170, 150, 210, 255)))
            using (var edge = new Pen(Color.FromArgb(70, 120, 200), 3))
            using (var tent = new Pen(Color.FromArgb(160, 120, 180, 255), 5))
            {
                for (int i = 0; i < 6; i++)
                {
                    var pts = new PointF[6];
                    float x0 = cx - 55 + i * 22;
                    for (int k = 0; k < 6; k++)
                        pts[k] = new PointF(x0 + (float)Math.Sin(frame * 0.15 + i + k * 0.8) * 7f, by - 125 + k * 20);
                    g.DrawCurve(tent, pts);
                }
                g.FillPie(bell, cx - 75, by - 195, 150, 140, 180, 180);
                g.DrawArc(edge, cx - 75, by - 195, 150, 140, 180, 180);
                g.FillEllipse(Brushes.White, cx - 32, by - 150, 22, 26);
                g.FillEllipse(Brushes.White, cx + 10, by - 150, 22, 26);
                g.FillEllipse(Brushes.Black, cx - 25, by - 142, 9, 12);
                g.FillEllipse(Brushes.Black, cx + 17, by - 142, 9, 12);
                g.DrawArc(edge, cx - 14, by - 128, 28, 16, 20, 140);
            }
        }

        private static void DrawStormOwl(Graphics g, float cx, float by)
        {
            using (var body = new SolidBrush(Color.FromArgb(95, 85, 140)))
            using (var belly = new SolidBrush(Color.FromArgb(190, 180, 225)))
            using (var edge = new Pen(Color.FromArgb(40, 30, 80), 3))
            using (var yellow = new SolidBrush(Color.Gold))
            using (var orange = new SolidBrush(Color.FromArgb(255, 160, 40)))
            {
                g.FillEllipse(body, cx - 65, by - 170, 130, 165);
                g.DrawEllipse(edge, cx - 65, by - 170, 130, 165);
                g.FillEllipse(belly, cx - 38, by - 110, 76, 90);
                g.FillPolygon(body, new[] { new PointF(cx - 55, by - 150), new PointF(cx - 50, by - 195), new PointF(cx - 22, by - 165) });
                g.FillPolygon(body, new[] { new PointF(cx + 55, by - 150), new PointF(cx + 50, by - 195), new PointF(cx + 22, by - 165) });
                g.FillEllipse(Brushes.White, cx - 46, by - 150, 38, 38);
                g.FillEllipse(Brushes.White, cx + 8, by - 150, 38, 38);
                g.FillEllipse(yellow, cx - 38, by - 142, 22, 22);
                g.FillEllipse(yellow, cx + 16, by - 142, 22, 22);
                g.FillEllipse(Brushes.Black, cx - 31, by - 135, 8, 8);
                g.FillEllipse(Brushes.Black, cx + 23, by - 135, 8, 8);
                g.FillPolygon(orange, new[] { new PointF(cx - 8, by - 118), new PointF(cx + 8, by - 118), new PointF(cx, by - 100) });
                g.FillPolygon(yellow, new[]
                {
                    new PointF(cx - 62, by - 100), new PointF(cx - 46, by - 100), new PointF(cx - 54, by - 82),
                    new PointF(cx - 44, by - 82), new PointF(cx - 66, by - 54), new PointF(cx - 60, by - 80), new PointF(cx - 70, by - 80)
                });
                g.FillPolygon(yellow, new[]
                {
                    new PointF(cx + 62, by - 100), new PointF(cx + 46, by - 100), new PointF(cx + 54, by - 82),
                    new PointF(cx + 44, by - 82), new PointF(cx + 66, by - 54), new PointF(cx + 60, by - 80), new PointF(cx + 70, by - 80)
                });
            }
        }

        private static void DrawHedgehog(Graphics g, float cx, float by)
        {
            using (var spikes = new SolidBrush(Color.FromArgb(110, 95, 130)))
            using (var ice = new SolidBrush(Color.FromArgb(210, 235, 255)))
            using (var skin = new SolidBrush(Color.FromArgb(235, 205, 170)))
            using (var edge = new Pen(Color.FromArgb(50, 40, 70), 3))
            {
                // иглы по верху тела, каждая третья — льдинка
                for (int i = 0; i < 11; i++)
                {
                    double ang = (200 + i * 14) * Math.PI / 180;
                    double a1 = ang - 0.13;
                    double a2 = ang + 0.13;
                    var tri = new[]
                    {
                        new PointF(cx - 10 + (float)Math.Cos(a1) * 58, by - 70 + (float)Math.Sin(a1) * 48),
                        new PointF(cx - 10 + (float)Math.Cos(ang) * 100, by - 70 + (float)Math.Sin(ang) * 88),
                        new PointF(cx - 10 + (float)Math.Cos(a2) * 58, by - 70 + (float)Math.Sin(a2) * 48)
                    };
                    g.FillPolygon(i % 3 == 1 ? (Brush)ice : spikes, tri);
                }
                g.FillEllipse(spikes, cx - 70, by - 120, 130, 105);
                g.DrawEllipse(edge, cx - 70, by - 120, 130, 105);
                g.FillEllipse(skin, cx - 30, by - 22, 24, 14);
                g.FillEllipse(skin, cx + 20, by - 22, 24, 14);
                g.FillEllipse(skin, cx + 30, by - 90, 56, 50);
                g.DrawEllipse(edge, cx + 30, by - 90, 56, 50);
                g.FillEllipse(Brushes.Black, cx + 54, by - 76, 7, 9);
                g.FillEllipse(Brushes.Black, cx + 76, by - 68, 10, 8);
            }
        }

        // Развилка: count дверей с номерами
        private void DrawDoors(Graphics g, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = 400 + (i - (count - 1) / 2f) * 220;
                using (var door = new SolidBrush(Color.FromArgb(120, 75, 45)))
                using (var frame = new Pen(Color.FromArgb(60, 40, 25), 4))
                {
                    g.FillRectangle(door, x - 50, 130, 100, 170);
                    g.DrawRectangle(frame, x - 50, 130, 100, 170);
                }
                g.FillEllipse(Brushes.Gold, x + 28, 215, 12, 12);
                g.DrawString((i + 1).ToString(), fBig, Brushes.White, new RectangleF(x - 50, 85, 100, 40), center);
            }
        }

        private static void DrawKing(Graphics g, float cx, float by)
        {
            using (var cloud = new SolidBrush(Color.FromArgb(70, 55, 110)))
            using (var edge = new Pen(Color.FromArgb(30, 20, 60), 3))
            using (var gold = new SolidBrush(Color.Gold))
            using (var red = new SolidBrush(Color.Red))
            {
                g.FillEllipse(cloud, cx - 120, by - 150, 240, 120);
                g.FillEllipse(cloud, cx - 80, by - 215, 160, 120);
                g.DrawEllipse(edge, cx - 80, by - 215, 160, 120);

                g.FillPolygon(gold, new[]
                {
                    new PointF(cx - 45, by - 205), new PointF(cx - 45, by - 245), new PointF(cx - 22, by - 222),
                    new PointF(cx, by - 252), new PointF(cx + 22, by - 222), new PointF(cx + 45, by - 245),
                    new PointF(cx + 45, by - 205)
                });

                g.FillEllipse(Brushes.White, cx - 42, by - 175, 30, 22);
                g.FillEllipse(Brushes.White, cx + 12, by - 175, 30, 22);
                g.FillEllipse(red, cx - 32, by - 171, 14, 14);
                g.FillEllipse(red, cx + 22, by - 171, 14, 14);
                using (var brow = new Pen(Color.Black, 5))
                {
                    g.DrawLine(brow, cx - 46, by - 188, cx - 10, by - 176);
                    g.DrawLine(brow, cx + 46, by - 188, cx + 10, by - 176);
                }
                g.DrawArc(edge, cx - 25, by - 148, 50, 30, 200, 140);

                Brush bolt = gold;
                g.FillPolygon(bolt, new[]
                {
                    new PointF(cx - 135, by - 120), new PointF(cx - 105, by - 120), new PointF(cx - 118, by - 90),
                    new PointF(cx - 100, by - 90), new PointF(cx - 140, by - 40), new PointF(cx - 128, by - 82),
                    new PointF(cx - 145, by - 82)
                });
                g.FillPolygon(bolt, new[]
                {
                    new PointF(cx + 135, by - 120), new PointF(cx + 105, by - 120), new PointF(cx + 118, by - 90),
                    new PointF(cx + 100, by - 90), new PointF(cx + 140, by - 40), new PointF(cx + 128, by - 82),
                    new PointF(cx + 145, by - 82)
                });
            }
        }
    }
}
