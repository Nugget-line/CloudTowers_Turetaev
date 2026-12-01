using System;
using System.Collections.Generic;
using MySqlConnector;

namespace CloudTowers
{
    public enum Scene { Auth, Login, Register, Menu, Records, Stats, Building, Fork, Battle, Shop, Result }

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
                    else if (key == 0) ExitRequested = true;
                    break;

                case Scene.Records:
                case Scene.Stats:
                case Scene.Result:
                    if (key == 0) Scene = Scene.Menu;
                    break;

                case Scene.Building:
                    if (key == 1) Go();
                    else if (key == 2) OpenShop();
                    else if (key == 4) UseItem(false, false);
                    else if (key == 5) UseItem(false, true);
                    else if (key == 0) { QuitSession(); Scene = Scene.Menu; }
                    break;

                case Scene.Fork:
                    if (key == 0) { ForkOptions.Clear(); ForkNote = ""; Scene = Scene.Building; }
                    else if (key <= ForkOptions.Count) ChoosePath(key);
                    else ForkNote = "* Нужно число от 1 до " + ForkOptions.Count + " (0 — назад).";
                    break;

                case Scene.Shop:
                    if (key == 1) BuyItem(false);
                    else if (key == 2) BuyItem(true);
                    else if (key == 0) Scene = Scene.Building;
                    break;

                case Scene.Battle:
                    if (HasMessage || Enemy == null) return;
                    if (key == 1) Attack();
                    else if (key == 2) Talk();
                    else if (key == 3) Spare();
                    else if (key == 4) UseItem(true, false);
                    else if (key == 5) UseItem(true, true);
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
                ClearForm();
                Notice = "Добро пожаловать, " + name + "!";
                Scene = Scene.Menu;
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
            Notice = "Сервер недоступен, игра без сохранения";
            Scene = Scene.Menu;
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

        // ---------- Списки (R4) ----------

        // Заполняет список жителей стартовыми данными (5 штук, без босса)
        private void FillList()
        {
            monsters.Clear();
            for (int id = 0; id < Enemy.BossId; id++)
                monsters.Add(Enemy.Create(id));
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
            ForkOptions.Clear();
            ForkNote = "";
            msgs.Clear();
            onDone = null;
            FillList();
        }

        private void NewGame()
        {
            ResetState();
            Notice = "";
            Info = "* Ты стоишь на краю здания «Нижние облака». Впереди слышны шорохи.";
            StartSession();
            if (!AuthScreen.IsGuest && sessionId == -1) Info = "* " + SaveNote + ".";
            Scene = Scene.Building;
        }

        private void OpenShop()
        {
            ShopInfo = "* Пирог — " + PiePrice + " золота (+" + PieHeal + " HP). Торт со вкусом пельменей — "
                       + CakePrice + " золота (+" + CakeHeal + " HP).";
            Scene = Scene.Shop;
        }

        private void Go()
        {
            if (EnemyIndex >= EncountersPerBuilding)
            {
                Building++;
                EnemyIndex = 0;
                Info = "* Ты поднялся в «Грозовую башню». Воздух гудит от молний.";
            }
            else if (Building == 1 && EnemyIndex == EncountersPerBuilding - 1)
            {
                StartBattle(Enemy.Create(Enemy.BossId));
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
            Say(null, Enemy.Intro);
        }

        private void Attack()
        {
            int dmg = Rnd.Next(HitMin, HitMax + 1);
            Enemy.Hp -= dmg;
            EnemyHurt = 14;
            if (Enemy.Hp <= 0)
            {
                Enemy.Hp = 0;
                KilledAnyone = true;
                Hero.Gold += Enemy.RewardGold;
                Hero.Score += Enemy.RewardScore;
                Say(EndBattle,
                    "* Ты ударил: -" + dmg + " HP.",
                    "* " + Enemy.Name + " побеждён! +" + Enemy.RewardGold + " золота, +" + Enemy.RewardScore + " очков.");
            }
            else
            {
                Say(EnemyTurn, "* Ты ударил: -" + dmg + " HP.");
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

        // Съедает пирог (cake == false) или торт (cake == true)
        private void UseItem(bool inBattle, bool cake)
        {
            int have = cake ? Hero.Cakes : Hero.Pies;
            if (have <= 0)
            {
                Notify(inBattle, "* У тебя нет " + (cake ? "тортов" : "пирогов") + ". Их можно купить в магазине.", false);
                return;
            }
            if (Hero.Hp >= Hero.MaxHp)
            {
                Notify(inBattle, "* Здоровье и так полное.", false);
                return;
            }
            int before = Hero.Hp;
            Hero.Hp = Math.Min(Hero.MaxHp, Hero.Hp + (cake ? CakeHeal : PieHeal));
            if (cake) Hero.Cakes--; else Hero.Pies--;
            string food = cake ? "торт со вкусом пельменей. Вкус странный, но сытный" : "пирог";
            Notify(inBattle, "* Ты съел " + food + ". +" + (Hero.Hp - before) + " HP.", true);
        }

        // Покупает пирог (cake == false) или торт (cake == true)
        private void BuyItem(bool cake)
        {
            int price = cake ? CakePrice : PiePrice;
            if (Hero.Gold < price)
            {
                ShopInfo = "* Не хватает золота.";
                return;
            }
            Hero.Gold -= price;
            if (cake) Hero.Cakes++; else Hero.Pies++;
            ShopInfo = "* Ты купил " + (cake ? "торт со вкусом пельменей" : "пирог") + ". Спасибо!";
        }

        private void EnemyTurn()
        {
            int dmg = Math.Max(1, Enemy.Atk - Hero.Def);
            Hero.Hp -= dmg;
            HeroHurt = 14;
            if (Hero.Hp <= 0)
            {
                Hero.Hp = 0;
                Say(delegate { Finish(false); },
                    "* " + Enemy.Name + " атакует: -" + dmg + " HP.",
                    "* Ты падаешь сквозь облака...");
            }
            else
            {
                Round++;
                Say(null, "* " + Enemy.Name + " атакует: -" + dmg + " HP.");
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

        private void Finish(bool won)
        {
            Won = won;
            GotPeaceBonus = won && !KilledAnyone;
            if (GotPeaceBonus) Hero.Score += PeaceBonus;
            EndSession(won ? "win" : "lose");
            Scene = Scene.Result;
        }
    }
}
