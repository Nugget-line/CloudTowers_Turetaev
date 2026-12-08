using System;
using System.Collections.Generic;
using MySqlConnector;

namespace CloudTowers
{
    public enum Scene { Auth, Login, Register, Menu, Records, Stats, Building, Fork, Battle, Shop, Result, Achievements, Story, Buff }

    // Вся логика игры. Рисованием и вводом занимается GameForm.
    public class Game
    {
        public const string Version = "v0.8";

        // Стартовые значения состояния (константы)
        public const int StartHealth = 100;
        public const int StartGold = 20;
        public const int StartScore = 0;
        public const int StartPies = 0;
        public const int StartCakes = 0;

        // F1: урон героя — случайное целое от HitMin до HitMax включительно
        public const int HitMin = 8;
        public const int HitMax = 12;

        // Магазин
        public const int PiePrice = 10;
        public const int PieHeal = 30;
        public const int CakePrice = 25;
        public const int CakeHeal = 60;

        private const int PeaceBonus = 50;
        private const int EncountersPerBuilding = 2;
        private const int MaxPaths = 3;

        // Один генератор случайных чисел на всю игру
        public static readonly Random Rnd = new Random();
        public static readonly string[] PathNames = { "Налево", "Прямо", "Направо" };
        private static readonly string[] BuildingNames = { "Нижние облака", "Грозовая башня" };

        public Scene Scene = Scene.Auth;
        public Hero Hero = new Hero();
        public Enemy Enemy;
        public int Building;
        public int EnemyIndex;
        public int Round = 1;
        public bool KilledAnyone;
        public bool Won;
        public bool GotPeaceBonus;
        public bool BossKilled;

        // Удары (отзыв Даниила): критический удар и мощный удар с перезарядкой
        public const int HeavyMin = 14;
        public const int HeavyMax = 20;
        private const int HeavyMissPercent = 30;
        private const int HeavyDelay = 3;
        private const int CritBase = 10;
        public const int PopupLen = 30;
        public int HeavyCooldown;
        public int Shake;                       // тряска экрана при критическом ударе
        public string EnemyPopup = "";          // всплывающее число урона над жителем
        public int EnemyPopupTicks;
        public bool EnemyPopupCrit;
        public string HeroPopup = "";           // всплывающее число урона по герою
        public int HeroPopupTicks;

        // Сюжет (отзыв Нурислама): финалы и дары облаков (отзыв Нурса)
        public string Ending = "";
        public string EndingTitle = "";
        public List<Buff> BuffOptions = new List<Buff>();
        private List<Buff> allBuffs = new List<Buff>();
        private string afterBuffInfo = "";

        // Достижения: окно-уведомление и экран со списком
        public const int ToastLen = 130;                 // сколько тиков (по 33 мс) висит уведомление
        public string ToastTitle = "";
        public int ToastTicks;
        public List<(string Title, string Desc, bool Earned)> AchList = new List<(string Title, string Desc, bool Earned)>();
        private readonly Queue<string> toasts = new Queue<string>();
        private readonly HashSet<string> awarded = new HashSet<string>();

        private const int RichGold = 60;
        public const int ElixirPrice = 45;
        public const int ElixirHeal = 100;

        // Магазин текущего здания
        public List<ShopItem> ShopItems = new List<ShopItem>();
        private static readonly string[] ShopNames = { "Лавка облачного пекаря", "Грозовая лавка" };
        private static readonly Dictionary<string, int> Heals = new Dictionary<string, int>
        {
            { "pie", PieHeal }, { "cake", CakeHeal }, { "elixir", ElixirHeal }
        };
        public string Info = "";
        public string ShopInfo = "";
        public string ForkNote = "";
        public bool ExitRequested;
        public int HeroHurt;
        public int EnemyHurt;
        public string Notice = "";      // сообщение на экранах входа и в меню
        public string SaveNote = "";    // сохранилась ли партия
        public string DataNote = "";    // почему нет рекордов или статистики

        // Поля ввода на экранах входа и регистрации
        public string LoginText = "";
        public string PasswordText = "";
        public string RepeatText = "";
        public int Field;               // 0 логин, 1 пароль, 2 повтор пароля

        // Данные из базы
        public List<(string Name, int Best)> TopPlayers = new List<(string Name, int Best)>();
        public int StatGames;
        public int StatWins;
        public int StatBest;
        public DateTime? StatLast;

        private const string Difficulty = "normal";   // выбора сложности в игре пока нет
        private long sessionId = -1;                  // -1: партия не записывается

        public bool HasSave;                                        // есть сохранение: кнопка «Продолжить»
        private Enemy boss;
        private readonly List<Enemy> allMonsters = new List<Enemy>();   // все обычные жители партии

        // Список ещё не встреченных жителей (R4) и варианты текущей развилки
        private readonly List<Enemy> monsters = new List<Enemy>();
        public readonly List<Enemy> ForkOptions = new List<Enemy>();

        private readonly Queue<string> msgs = new Queue<string>();
        private Action onDone;

        public Game()
        {
            if (!Database.TestConnection()) StartGuestMode();
        }

        public bool IsTextInput
        {
            get { return Scene == Scene.Login || Scene == Scene.Register; }
        }

        public string BuildingName
        {
            get { return BuildingNames[Building]; }
        }

        public bool HasMessage
        {
            get { return msgs.Count > 0; }
        }

        public string CurrentMessage
        {
            get { return msgs.Count > 0 ? msgs.Peek() : ""; }
        }

        // Подсказка в рамке, когда игрок выбирает действие в бою
        public string BattlePrompt
        {
            get
            {
                if (Enemy == null) return "";
                if (Enemy.CanBeSpared) return "* " + Enemy.Name + " готов к пощаде. Что будешь делать?";
                return "* Что будешь делать?";
            }
        }

        public void Tick()
        {
            if (HeroHurt > 0) HeroHurt--;
            if (EnemyHurt > 0) EnemyHurt--;
            if (Shake > 0) Shake--;
            if (EnemyPopupTicks > 0) EnemyPopupTicks--;
            if (HeroPopupTicks > 0) HeroPopupTicks--;

            if (ToastTicks > 0) ToastTicks--;
            if (ToastTicks == 0 && toasts.Count > 0)
            {
                ToastTitle = toasts.Dequeue();
                ToastTicks = ToastLen;
            }
        }

        // ---------- Ввод ----------

        public void Command(int key)
        {
            switch (Scene)
            {
                case Scene.Auth:
                    if (key == 1) OpenForm(Scene.Login);
                    else if (key == 2) OpenForm(Scene.Register);
                    else if (key == 0) ExitRequested = true;
                    break;

                case Scene.Login:
                case Scene.Register:
                    if (key == 1) ConfirmField();
                    else if (key == 0) CancelForm();
                    break;

                case Scene.Menu:
                    if (key == 1) NewGame();
                    else if (key == 2) ShowRecords();
                    else if (key == 3) ShowStats();
                    else if (key == 4 && HasSave) ContinueGame();
                    else if (key == 5) ShowAchievements();
                    else if (key == 0) ExitRequested = true;
                    break;

                case Scene.Buff:
                    if (key >= 1 && key <= BuffOptions.Count) ChooseBuff(key);
                    break;

                case Scene.Story:
                    break;

                case Scene.Records:
                case Scene.Stats:
                case Scene.Result:
                case Scene.Achievements:
                    if (key == 0) GoMenu();
                    break;

                case Scene.Building:
                    if (key == 1) Go();
                    else if (key == 2) OpenShop();
                    else if (key == 4) UseItem(false, "pie");
                    else if (key == 5) UseItem(false, "cake");
                    else if (key == 6) UseItem(false, "elixir");
                    else if (key == 0) ExitToMenu();
                    break;

                case Scene.Fork:
                    if (key == 0) { ForkOptions.Clear(); ForkNote = ""; Scene = Scene.Building; }
                    else if (key <= ForkOptions.Count) ChoosePath(key);
                    else ForkNote = "* Нужно число от 1 до " + ForkOptions.Count + " (0 — назад).";
                    break;

                case Scene.Shop:
                    if (key >= 1 && key <= ShopItems.Count) BuyItem(key);
                    else if (key == 0) Scene = Scene.Building;
                    break;

                case Scene.Battle:
                    if (HasMessage || Enemy == null) return;
                    if (key == 1) Attack();
                    else if (key == 2) Talk();
                    else if (key == 3) Spare();
                    else if (key == 4) UseItem(true, "pie");
                    else if (key == 5) UseItem(true, "cake");
                    else if (key == 6) UseItem(true, "elixir");
                    else if (key == 7) HeavyStrike();
                    break;
            }
        }

        // Переход к следующему сообщению в бою
        public void Advance()
        {
            if (msgs.Count == 0) return;
            msgs.Dequeue();
            if (msgs.Count == 0 && onDone != null)
            {
                Action d = onDone;
                onDone = null;
                d();
            }
        }

        // ---------- Вход и регистрация ----------

        public void TypeChar(char c)
        {
            if (!IsTextInput) return;
            if (Field == 0) { if (LoginText.Length < 20) LoginText += c; }
            else if (Field == 1) { if (PasswordText.Length < 30) PasswordText += c; }
            else if (RepeatText.Length < 30) RepeatText += c;
        }

        public void Backspace()
        {
            if (!IsTextInput) return;
            if (Field == 0) LoginText = CutLast(LoginText);
            else if (Field == 1) PasswordText = CutLast(PasswordText);
            else RepeatText = CutLast(RepeatText);
        }

        private static string CutLast(string text)
        {
            return text.Length > 0 ? text.Substring(0, text.Length - 1) : text;
        }

        private void OpenForm(Scene form)
        {
            ClearForm();
            Notice = "";
            Scene = form;
        }

        private void ClearForm()
        {
            LoginText = "";
            PasswordText = "";
            RepeatText = "";
            Field = 0;
        }

        public void CancelForm()
        {
            if (!IsTextInput) return;
            ClearForm();
            Notice = "";
            Scene = Scene.Auth;
        }

        // Enter: проверить текущее поле и перейти дальше
        public void ConfirmField()
        {
            if (!IsTextInput) return;
            Notice = "";
            if (Scene == Scene.Login)
            {
                if (Field == 0) Field = 1;
                else TryLogin();
                return;
            }

            if (Field == 0)
            {
                string error = AuthScreen.CheckLogin(LoginText);
                if (error == null) Field = 1;
                else { Notice = error; LoginText = ""; }
            }
            else if (Field == 1)
            {
                string error = AuthScreen.CheckPassword(PasswordText);
                if (error == null) Field = 2;
                else { Notice = error; PasswordText = ""; }
            }
            else if (RepeatText != PasswordText)
            {
                Notice = "Пароли не совпадают";
                PasswordText = "";
                RepeatText = "";
                Field = 1;
            }
            else TryRegister();
        }

        private void TryLogin()
        {
            try
            {
                string name = LoginText.Trim();
                int id = Database.Login(name, PasswordText);
                if (id == -1)
                {
                    ClearForm();
                    Notice = "Неверный логин или пароль";
                    return;
                }
                AuthScreen.SignIn(id, name);
                awarded.Clear();
                ClearForm();
                GoMenu();
                Notice = "Добро пожаловать, " + name + "!";
            }
            catch (MySqlException)
            {
                StartGuestMode();
            }
        }

        private void TryRegister()
        {
            try
            {
                if (Database.Register(LoginText, PasswordText))
                {
                    ClearForm();
                    Notice = "Регистрация успешна. Теперь войдите.";
                    Scene = Scene.Auth;
                }
                else
                {
                    ClearForm();
                    Notice = "Такой игрок уже есть";
                }
            }
            catch (MySqlException)
            {
                StartGuestMode();
            }
        }

        private void StartGuestMode()
        {
            AuthScreen.SetGuest();
            ClearForm();
            GoMenu();
            Notice = "Сервер недоступен, игра без сохранения";
        }

        // ---------- Запись партии ----------

        private void StartSession()
        {
            sessionId = -1;
            SaveNote = "Партия не сохраняется";
            if (AuthScreen.IsGuest) return;
            try
            {
                sessionId = Database.StartSession(AuthScreen.CurrentUserId, Difficulty);
                SaveNote = "";
            }
            catch (MySqlException)
            {
                SaveNote = "Сервер недоступен, партия не сохраняется";
            }
        }

        private void EndSession(string result)
        {
            if (sessionId == -1) return;
            try
            {
                Database.EndSession(sessionId, Hero.Score, result);
                SaveNote = "Результат сохранён";
            }
            catch (MySqlException)
            {
                SaveNote = "Сервер недоступен, результат не сохранён";
            }
            sessionId = -1;
        }

        // Выход из незаконченной партии (кнопка 0 или закрытие окна)
        public void QuitSession()
        {
            EndSession("quit");
        }

        // ---------- Сохранение прогресса ----------

        private void GoMenu()
        {
            Scene = Scene.Menu;
            CheckSave();
        }

        private void CheckSave()
        {
            HasSave = false;
            if (AuthScreen.IsGuest) return;
            try { HasSave = Database.HasSave(AuthScreen.CurrentUserId); }
            catch (MySqlException) { }
        }

        private void ExitToMenu()
        {
            string note = SaveProgress();
            QuitSession();
            GoMenu();
            Notice = note;
        }

        // Закрытие окна: прогресс сохраняется, партия записывается как «quit»
        public void ExitGame()
        {
            SaveProgress();
            QuitSession();
        }

        // Сохраняет партию, если игрок вошёл и находится не в бою. Возвращает сообщение для меню.
        private string SaveProgress()
        {
            if (AuthScreen.IsGuest) return "";
            if (Scene != Scene.Building && Scene != Scene.Fork && Scene != Scene.Shop) return "";

            var met = new List<string>();
            foreach (Enemy e in allMonsters)
                if (!monsters.Contains(e)) met.Add(e.DbId.ToString());

            var data = new SaveData
            {
                Building = Building,
                EnemyIndex = EnemyIndex,
                Round = Round,
                Hp = Hero.Hp,
                Gold = Hero.Gold,
                Score = Hero.Score,
                Pies = Hero.Pies,
                Cakes = Hero.Cakes,
                Elixirs = Hero.Elixirs,
                Buffs = string.Join(",", Hero.BuffIds),
                KilledAnyone = KilledAnyone,
                Met = string.Join(",", met)
            };
            try
            {
                Database.SaveGame(AuthScreen.CurrentUserId, data);
                return "Игра сохранена";
            }
            catch (MySqlException)
            {
                return "Сервер недоступен, прогресс не сохранён";
            }
        }

        private void ContinueGame()
        {
            try
            {
                SaveData d = Database.LoadSave(AuthScreen.CurrentUserId);
                if (d == null)
                {
                    HasSave = false;
                    Notice = "Сохранение не найдено";
                    return;
                }

                ResetState();
                Building = Math.Max(0, Math.Min(1, d.Building));
                EnemyIndex = d.EnemyIndex;
                Round = d.Round;
                KilledAnyone = d.KilledAnyone;
                Hero.Hp = Math.Min(d.Hp, Hero.MaxHp);
                Hero.Gold = d.Gold;
                Hero.Score = d.Score;
                Hero.Pies = d.Pies;
                Hero.Cakes = d.Cakes;
                Hero.Elixirs = d.Elixirs;
                foreach (string part in d.Buffs.Split(','))
                {
                    int buffId;
                    if (!int.TryParse(part, out buffId)) continue;
                    foreach (Buff b in allBuffs)
                        if (b.Id == buffId) ApplyBuff(b);
                }
                foreach (string part in d.Met.Split(','))
                {
                    int id;
                    if (int.TryParse(part, out id)) monsters.RemoveAll(m => m.DbId == id);
                }

                Notice = "";
                Info = "* Ты продолжаешь путь. Сохранение загружено.";
                StartSession();
                if (!AuthScreen.IsGuest && sessionId == -1) Info = "* " + SaveNote + ".";
                SyncInventory();
                Scene = Scene.Building;
            }
            catch (MySqlException)
            {
                Notice = "Сервер недоступен";
            }
        }

        // После победы или поражения сохранение удаляется
        private void DeleteSave()
        {
            if (AuthScreen.IsGuest) return;
            try { Database.DeleteSave(AuthScreen.CurrentUserId); }
            catch (MySqlException) { }
        }

        // ---------- Списки (R4) ----------

        // Заполняет список жителей стартовыми данными (5 штук, без босса)
        // Жители берутся из таблицы enemies; если базы нет или она пуста — из кода
        private void FillList()
        {
            monsters.Clear();
            allMonsters.Clear();
            boss = null;

            List<Enemy> loaded = LoadEnemies();
            if (loaded == null)
            {
                loaded = new List<Enemy>();
                for (int id = 0; id <= Enemy.BossId; id++)
                {
                    Enemy e = Enemy.Create(id);
                    e.DbId = id + 1;
                    loaded.Add(e);
                }
            }

            foreach (Enemy e in loaded)
            {
                if (e.IsBoss) { if (boss == null) boss = e; }
                else allMonsters.Add(e);
            }
            if (boss == null) boss = Enemy.Create(Enemy.BossId);
            monsters.AddRange(allMonsters);
        }

        private static List<Enemy> LoadEnemies()
        {
            if (AuthScreen.IsGuest) return null;
            try
            {
                List<Enemy> list = Database.LoadEnemies();
                return list.Count >= 2 ? list : null;
            }
            catch (MySqlException)
            {
                return null;
            }
        }

        // Текст развилки: пронумерованный список путей с подсказками
        public string ShowList()
        {
            string text = ForkNote != "" ? ForkNote : "* Куда пойти?";
            for (int i = 0; i < ForkOptions.Count; i++)
                text += "\n" + (i + 1) + ") " + PathNames[i] + ": " + ForkOptions[i].Hint + ".";
            return text;
        }

        // Выбирает до трёх разных жителей из списка для развилки
        private void OpenFork()
        {
            ForkOptions.Clear();
            ForkNote = "";
            if (monsters.Count == 0)
            {
                EnemyIndex++;
                Info = "* Все жители уже встречены. Путь свободен.";
                return;
            }
            var pool = new List<Enemy>(monsters);
            int count = Math.Min(MaxPaths, pool.Count);
            for (int i = 0; i < count; i++)
            {
                int k = Rnd.Next(pool.Count);
                ForkOptions.Add(pool[k]);
                pool.RemoveAt(k);
            }
            Scene = Scene.Fork;
        }

        // Игрок выбрал путь с номером number (1..ForkOptions.Count)
        private void ChoosePath(int number)
        {
            Enemy chosen = ForkOptions[number - 1];
            if (monsters.Contains(chosen)) monsters.Remove(chosen);
            ForkOptions.Clear();
            ForkNote = "";
            StartBattle(chosen);
        }

        // ---------- Игровой процесс ----------

        private void Say(Action done, params string[] lines)
        {
            msgs.Clear();
            foreach (string l in lines) msgs.Enqueue(l);
            onDone = done;
        }

        private void ShowRecords()
        {
            TopPlayers.Clear();
            DataNote = "";
            Scene = Scene.Records;
            if (AuthScreen.IsGuest)
            {
                DataNote = "Рекорды недоступны в режиме гостя";
                return;
            }
            try
            {
                TopPlayers = Database.GetTopPlayers();
                if (TopPlayers.Count == 0) DataNote = "Пока пусто. Сыграй партию!";
            }
            catch (MySqlException)
            {
                DataNote = "Сервер недоступен";
            }
        }

        private void ShowStats()
        {
            DataNote = "";
            Scene = Scene.Stats;
            if (AuthScreen.IsGuest)
            {
                DataNote = "Статистика недоступна в режиме гостя";
                return;
            }
            try
            {
                var stats = Database.GetStats(AuthScreen.CurrentUserId);
                StatGames = stats.Games;
                StatWins = stats.Wins;
                StatBest = stats.Best;
                StatLast = stats.Last;
            }
            catch (MySqlException)
            {
                DataNote = "Сервер недоступен";
            }
        }

        // Сбрасывает всё состояние партии к стартовым значениям
        private void ResetState()
        {
            Hero = new Hero();
            Enemy = null;
            Building = 0;
            EnemyIndex = 0;
            Round = 1;
            KilledAnyone = false;
            Won = false;
            GotPeaceBonus = false;
            BossKilled = false;
            ForkOptions.Clear();
            ForkNote = "";
            msgs.Clear();
            onDone = null;
            HeavyCooldown = 0;
            FillList();
            LoadBuffs();
        }

        private void NewGame()
        {
            ResetState();
            Notice = "";
            afterBuffInfo = "Впереди слышны шорохи.";
            StartSession();
            if (!AuthScreen.IsGuest && sessionId == -1) afterBuffInfo = SaveNote + ".";
            SyncInventory();
            Scene = Scene.Story;
            Say(OpenBuffChoice,
                "* Ты стоишь на краю здания «Нижние облака».",
                "* Ветер шепчет: «Облака помнят тех, кто идёт вверх...»",
                "* К тебе падает дар облаков. Выбери его.");
        }

        // Магазин зависит от здания: свой ассортимент и свои цены (таблица shop_stock)
        private void OpenShop()
        {
            ShopItems = LoadShop();
            string text = "* " + ShopNames[Building] + ".";
            foreach (ShopItem it in ShopItems)
                text += " " + it.Title + " — " + it.Price + " (+" + it.Heal + " HP).";
            ShopInfo = text;
            Scene = Scene.Shop;
        }

        private List<ShopItem> LoadShop()
        {
            if (!AuthScreen.IsGuest)
            {
                try
                {
                    List<ShopItem> list = Database.LoadShop(Building);
                    if (list.Count > 0)
                    {
                        foreach (ShopItem it in list) Heals[it.Code] = it.Heal;
                        return list;
                    }
                }
                catch (MySqlException) { }
            }

            // Запасной вариант без базы
            var items = new List<ShopItem>();
            items.Add(new ShopItem { Code = "pie", Title = "Пирог", Price = Building == 0 ? PiePrice : PiePrice + 4, Heal = PieHeal });
            if (Building == 0)
                items.Add(new ShopItem { Code = "cake", Title = "Торт со вкусом пельменей", Price = CakePrice, Heal = CakeHeal });
            else
                items.Add(new ShopItem { Code = "elixir", Title = "Громовой эликсир", Price = ElixirPrice, Heal = ElixirHeal });
            return items;
        }

        private void Go()
        {
            if (EnemyIndex >= EncountersPerBuilding)
            {
                Building++;
                EnemyIndex = 0;
                afterBuffInfo = "Воздух гудит от молний.";
                Scene = Scene.Story;
                Say(OpenBuffChoice,
                    "* Ты поднимаешься в «Грозовую башню». Тебя ждёт Старый Ветер — дух облаков.",
                    "* «Король Бури не злодей. Он держит грозу взаперти, чтобы башни не рухнули».",
                    KilledAnyone
                        ? "* «Но ты уже пролил кровь облаков... Гроза это чувствует»."
                        : "* «Ты ещё никого не обидел. Гроза тебя пропустит».",
                    "* «Возьми мой дар — он пригодится в тронном зале».");
            }
            else if (Building == 1 && EnemyIndex == EncountersPerBuilding - 1)
            {
                StartBattle(boss);
            }
            else
            {
                OpenFork();
            }
        }

        private void StartBattle(Enemy opponent)
        {
            Enemy = opponent;
            Scene = Scene.Battle;
            HeavyCooldown = 0;
            if (Enemy.IsBoss)
                Say(null, Enemy.Intro,
                    "* «Я ждал тебя. Гроза живёт во мне и рвётся наружу. Останови её — словом или мечом!»");
            else
                Say(null, Enemy.Intro);
        }

        private void Attack()
        {
            Strike(false);
        }

        // Мощный удар: больше урона, но может промахнуться и перезаряжается
        private void HeavyStrike()
        {
            Strike(true);
        }

        private void Strike(bool heavy)
        {
            if (heavy && HeavyCooldown > 0)
            {
                Say(null, "* Мощный удар ещё не готов. Подожди ходов: " + HeavyCooldown + ".");
                return;
            }

            int dmg;
            if (heavy)
            {
                HeavyCooldown = HeavyDelay;
                if (Rnd.Next(100) < HeavyMissPercent)
                {
                    EnemyPopup = "Мимо!";
                    EnemyPopupCrit = false;
                    EnemyPopupTicks = PopupLen;
                    Say(EnemyTurn, "* Мощный удар прошёл мимо!");
                    return;
                }
                dmg = Rnd.Next(HeavyMin, HeavyMax + 1) + Hero.BonusAtk;
            }
            else
            {
                dmg = Rnd.Next(HitMin, HitMax + 1) + Hero.BonusAtk;
            }

            bool crit = Rnd.Next(100) < CritBase + Hero.CritChance;
            if (crit)
            {
                dmg *= 2;
                Shake = 12;
                Award("crit");
            }

            Enemy.Hp -= dmg;
            EnemyHurt = crit ? 22 : 14;
            EnemyPopup = (crit ? "КРИТ! -" : "-") + dmg;
            EnemyPopupCrit = crit;
            EnemyPopupTicks = PopupLen;

            string hit = crit ? "* Критический удар! -" + dmg + " HP."
                              : (heavy ? "* Мощный удар: -" : "* Ты ударил: -") + dmg + " HP.";

            if (Enemy.Hp <= 0)
            {
                Enemy.Hp = 0;
                KilledAnyone = true;
                Hero.Gold += Enemy.RewardGold;
                Hero.Score += Enemy.RewardScore;
                if (Enemy.IsBoss) BossKilled = true;
                if (Hero.Gold >= RichGold) Award("rich");
                Say(EndBattle,
                    hit,
                    "* " + Enemy.Name + " побеждён! +" + Enemy.RewardGold + " золота, +" + Enemy.RewardScore + " очков.");
            }
            else
            {
                Say(EnemyTurn, hit);
            }
        }

        private void Talk()
        {
            Enemy.Talks++;
            string line = Enemy.TalkLines[Math.Min(Enemy.Talks, Enemy.TalkLines.Length) - 1];
            if (Enemy.Talks == 2)
                Say(EnemyTurn, line, "* Теперь " + Enemy.Name + " можно пощадить.");
            else
                Say(EnemyTurn, line);
        }

        private void Spare()
        {
            if (Enemy.CanBeSpared)
            {
                Hero.Score += Enemy.RewardScore;
                Award("diplomat");
                Say(EndBattle,
                    "* Ты пощадил: " + Enemy.Name + ".",
                    "* +" + Enemy.RewardScore + " очков (золота за пощаду нет).");
            }
            else
            {
                Say(EnemyTurn, "* " + Enemy.Name + " ещё не готов к пощаде. Попробуй поговорить.");
            }
        }

        // Показывает сообщение: в бою — как реплику (при endsTurn затем ходит враг), вне боя — в рамке здания
        private void Notify(bool inBattle, string text, bool endsTurn)
        {
            if (inBattle) Say(endsTurn ? (Action)EnemyTurn : null, text);
            else Info = text;
        }

        // ---------- Дары облаков (баффы) ----------

        // Дары берутся из таблицы buffs; без базы используется запасной список
        private void LoadBuffs()
        {
            allBuffs = null;
            if (!AuthScreen.IsGuest)
            {
                try
                {
                    List<Buff> list = Database.LoadBuffs();
                    if (list.Count > 0) allBuffs = list;
                }
                catch (MySqlException) { }
            }
            if (allBuffs == null)
            {
                allBuffs = new List<Buff>
                {
                    new Buff { Id = 1, Code = "power",  Title = "Сила бури",        Description = "+3 к урону",           AtkBonus = 3 },
                    new Buff { Id = 2, Code = "shield", Title = "Облачный щит",     Description = "+2 к защите",          DefBonus = 2 },
                    new Buff { Id = 3, Code = "regen",  Title = "Рассветный ветер", Description = "+3 HP каждый раунд",   Regen = 3 },
                    new Buff { Id = 4, Code = "luck",   Title = "Удача грозы",      Description = "+25% к шансу крита",   CritChance = 25 }
                };
            }
        }

        // Предлагает до 3 разных даров, которых у героя ещё нет
        private void OpenBuffChoice()
        {
            var pool = new List<Buff>();
            foreach (Buff b in allBuffs)
                if (!Hero.BuffIds.Contains(b.Id)) pool.Add(b);

            BuffOptions.Clear();
            int count = Math.Min(3, pool.Count);
            for (int i = 0; i < count; i++)
            {
                int k = Rnd.Next(pool.Count);
                BuffOptions.Add(pool[k]);
                pool.RemoveAt(k);
            }

            if (BuffOptions.Count == 0)
            {
                Info = "* " + afterBuffInfo;
                Scene = Scene.Building;
                return;
            }
            Scene = Scene.Buff;
        }

        public string ShowBuffs()
        {
            string text = "* Выбери дар облаков:";
            for (int i = 0; i < BuffOptions.Count; i++)
                text += "\n" + (i + 1) + ") " + BuffOptions[i].Title + ": " + BuffOptions[i].Description + ".";
            return text;
        }

        private void ChooseBuff(int number)
        {
            Buff b = BuffOptions[number - 1];
            ApplyBuff(b);
            BuffOptions.Clear();
            Info = "* Дар получен: " + b.Title + " (" + b.Description + "). " + afterBuffInfo;
            Scene = Scene.Building;
            if (Hero.BuffIds.Count >= 2) Award("blessed");
        }

        private void ApplyBuff(Buff b)
        {
            Hero.BonusAtk += b.AtkBonus;
            Hero.Def += b.DefBonus;
            Hero.Regen += b.Regen;
            Hero.CritChance += b.CritChance;
            Hero.BuffIds.Add(b.Id);
        }

        // Коды полученных даров (для строки статуса)
        public List<string> OwnedBuffCodes()
        {
            var list = new List<string>();
            foreach (int id in Hero.BuffIds)
                foreach (Buff b in allBuffs)
                    if (b.Id == id) list.Add(b.Code);
            return list;
        }

        // ---------- Предметы и достижения ----------

        private int Count(string code)
        {
            if (code == "pie") return Hero.Pies;
            if (code == "cake") return Hero.Cakes;
            return Hero.Elixirs;
        }

        private void AddItem(string code, int delta)
        {
            if (code == "pie") Hero.Pies += delta;
            else if (code == "cake") Hero.Cakes += delta;
            else Hero.Elixirs += delta;
        }

        private static string ItemPlural(string code)
        {
            if (code == "pie") return "пирогов";
            if (code == "cake") return "тортов";
            return "эликсиров";
        }

        private static string UseText(string code)
        {
            if (code == "pie") return "съел пирог";
            if (code == "cake") return "съел торт со вкусом пельменей. Вкус странный, но сытный";
            return "выпил громовой эликсир. По телу пробегает ток";
        }

        private static int HealOf(string code)
        {
            int heal;
            return Heals.TryGetValue(code, out heal) ? heal : PieHeal;
        }

        // Съедает пирог, торт или эликсир
        private void UseItem(bool inBattle, string code)
        {
            if (Count(code) <= 0)
            {
                Notify(inBattle, "* У тебя нет " + ItemPlural(code) + ". Их можно купить в магазине.", false);
                return;
            }
            if (Hero.Hp >= Hero.MaxHp)
            {
                Notify(inBattle, "* Здоровье и так полное.", false);
                return;
            }
            int before = Hero.Hp;
            Hero.Hp = Math.Min(Hero.MaxHp, Hero.Hp + HealOf(code));
            AddItem(code, -1);
            SyncInventory();
            if (code == "cake") Award("cake_lover");
            Notify(inBattle, "* Ты " + UseText(code) + ". +" + (Hero.Hp - before) + " HP.", true);
        }

        // Покупает товар с номером number (1..ShopItems.Count) в магазине текущего здания
        private void BuyItem(int number)
        {
            ShopItem it = ShopItems[number - 1];
            if (Hero.Gold < it.Price)
            {
                ShopInfo = "* Не хватает золота.";
                return;
            }
            Hero.Gold -= it.Price;
            AddItem(it.Code, 1);
            ShopInfo = "* Ты купил: " + it.Title + ". Спасибо!";

            if (!AuthScreen.IsGuest)
            {
                try { Database.RecordPurchase(AuthScreen.CurrentUserId, it.Code, Building, it.Price, Count(it.Code)); }
                catch (MySqlException) { }
            }
            if (it.Code == "elixir" && Building == 1) Award("merchant");
        }

        // Инвентарь игрока в таблице user_items
        private void SyncInventory()
        {
            if (AuthScreen.IsGuest) return;
            try { Database.SetInventory(AuthScreen.CurrentUserId, Hero.Pies, Hero.Cakes, Hero.Elixirs); }
            catch (MySqlException) { }
        }

        // Выдаёт достижение; при первом получении показывается уведомление
        private void Award(string code)
        {
            if (AuthScreen.IsGuest || awarded.Contains(code)) return;
            try
            {
                string title = Database.GrantAchievement(AuthScreen.CurrentUserId, code);
                awarded.Add(code);
                if (title != null) toasts.Enqueue(title);
            }
            catch (MySqlException) { }
        }

        private void ShowAchievements()
        {
            AchList.Clear();
            DataNote = "";
            Scene = Scene.Achievements;
            if (AuthScreen.IsGuest)
            {
                DataNote = "Достижения недоступны в режиме гостя";
                return;
            }
            try { AchList = Database.GetAchievements(AuthScreen.CurrentUserId); }
            catch (MySqlException) { DataNote = "Сервер недоступен"; }
        }

        private void EnemyTurn()
        {
            if (HeavyCooldown > 0) HeavyCooldown--;

            int dmg = Math.Max(1, Enemy.Atk - Hero.Def);
            Hero.Hp -= dmg;
            HeroHurt = 14;
            HeroPopup = "-" + dmg;
            HeroPopupTicks = PopupLen;
            string hit = "* " + Enemy.Name + " атакует: -" + dmg + " HP.";

            if (Hero.Hp <= 0)
            {
                Hero.Hp = 0;
                Say(delegate { Finish(false); }, hit, "* Ты падаешь сквозь облака...");
            }
            else
            {
                Round++;
                if (Hero.Regen > 0 && Hero.Hp < Hero.MaxHp)
                {
                    int before = Hero.Hp;
                    Hero.Hp = Math.Min(Hero.MaxHp, Hero.Hp + Hero.Regen);
                    Say(null, hit, "* Рассветный ветер лечит тебя: +" + (Hero.Hp - before) + " HP.");
                }
                else
                {
                    Say(null, hit);
                }
            }
        }

        private void EndBattle()
        {
            bool wasBoss = Enemy.IsBoss;
            Enemy = null;
            EnemyIndex++;
            Scene = Scene.Building;
            if (wasBoss) Finish(true);
            else if (Building == 1) Info = "* Впереди дверь в тронный зал. Слышен гром.";
            else if (EnemyIndex < EncountersPerBuilding) Info = "* Ты идёшь дальше по облачным коридорам.";
            else Info = "* В этом здании больше никого. Лестница ведёт выше.";
        }

        // Сюжетный финал зависит от того, как игрок прошёл игру
        private void SetEnding(bool won)
        {
            if (!won)
            {
                EndingTitle = "Финал-сон";
                Ending = "Ты падаешь сквозь облака... и просыпаешься на краю здания. Король Бури шепчет: «Попробуй ещё раз».";
            }
            else if (GotPeaceBonus)
            {
                EndingTitle = "Мирный финал";
                Ending = "Король Бури улыбается и открывает путь к небу. Тучи расходятся: ты принёс мир облакам.";
            }
            else if (BossKilled)
            {
                EndingTitle = "Горький финал";
                Ending = "Король Бури рассыпается дождём. Гроза вырвалась на свободу, и башни дрожат без своего стража.";
            }
            else
            {
                EndingTitle = "Финал пощады";
                Ending = "Король Бури прощает тебя, но облака помнят тех, кого ты победил.";
            }
        }

        private void Finish(bool won)
        {
            Won = won;
            GotPeaceBonus = won && !KilledAnyone;
            if (GotPeaceBonus) Hero.Score += PeaceBonus;
            SetEnding(won);
            EndSession(won ? "win" : "lose");
            DeleteSave();
            if (won)
            {
                Award("first_win");
                if (GotPeaceBonus) Award("peaceful");
                if (BossKilled) Award("storm_king");
            }
            Scene = Scene.Result;
        }
    }
}
