namespace CloudTowers
{
    // Вошедший игрок и правила регистрации. Экраны рисует GameForm.
    public static class AuthScreen
    {
        public static int CurrentUserId = -1;
        public static string CurrentUserName = "Гость";

        public static bool IsGuest
        {
            get { return CurrentUserId == -1; }
        }

        public static void SignIn(int id, string name)
        {
            CurrentUserId = id;
            CurrentUserName = name;
        }

        public static void SetGuest()
        {
            CurrentUserId = -1;
            CurrentUserName = "Гость";
        }

        // Возвращают подсказку об ошибке или null, если всё правильно
        public static string CheckLogin(string login)
        {
            bool hasSpace = false;
            foreach (char c in login)
                if (char.IsWhiteSpace(c)) hasSpace = true;
            if (login.Length < 3 || login.Length > 20 || hasSpace)
                return "Логин: 3-20 символов без пробелов";
            return null;
        }

        public static string CheckPassword(string password)
        {
            return password.Length < 4 ? "Пароль должен быть не короче 4 символов" : null;
        }
    }
}
