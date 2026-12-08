using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace CloudTowers
{
    class Database
    {
        const string ConnectionString =
            "Server=localhost;Port=3306;Database=game_db;User ID=game_app;Password=game123;Connection Timeout=3;";

        public static bool TestConnection()
        {
            try
            {
                using var conn = new MySqlConnection(ConnectionString);
                conn.Open();
                return true;
            }
            catch (MySqlException)
            {
                return false;
            }
        }

        static string Hash(string password)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            return Convert.ToHexString(bytes);   // 64 hex characters
        }

        public static bool Register(string username, string password)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "INSERT INTO users (username, password_hash) VALUES (@u, @p)", conn);
            cmd.Parameters.AddWithValue("@u", username);
            cmd.Parameters.AddWithValue("@p", Hash(password));
            try
            {
                cmd.ExecuteNonQuery();
                return true;
            }
            catch (MySqlException e) when (e.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                return false;   // username already taken
            }
        }

        // Returns the user id, or -1 if login or password is wrong
        public static int Login(string username, string password)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT id FROM users WHERE username = @u AND password_hash = @p", conn);
            cmd.Parameters.AddWithValue("@u", username);
            cmd.Parameters.AddWithValue("@p", Hash(password));
            object id = cmd.ExecuteScalar();
            return id == null ? -1 : Convert.ToInt32(id);
        }

        public static long StartSession(int userId, string difficulty)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "INSERT INTO game_sessions (user_id, difficulty) VALUES (@uid, @d)", conn);
            cmd.Parameters.AddWithValue("@uid", userId);
            cmd.Parameters.AddWithValue("@d", difficulty);
            cmd.ExecuteNonQuery();
            return cmd.LastInsertedId;
        }

        public static void EndSession(long sessionId, int score, string result)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "UPDATE game_sessions SET ended_at = NOW(), score = @s, result = @r " +
                "WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@s", score);
            cmd.Parameters.AddWithValue("@r", result);
            cmd.Parameters.AddWithValue("@id", sessionId);
            cmd.ExecuteNonQuery();
        }

        // Top 5 players, finished games only
        public static List<(string Name, int Best)> GetTopPlayers()
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT u.username, MAX(s.score) AS best " +
                "FROM users u " +
                "JOIN game_sessions s ON s.user_id = u.id " +
                "WHERE s.ended_at IS NOT NULL " +
                "GROUP BY u.id, u.username " +
                "ORDER BY best DESC " +
                "LIMIT 5", conn);

            var list = new List<(string Name, int Best)>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add((reader.GetString(0), reader.GetInt32(1)));
            }
            return list;
        }

        public static (int Games, int Wins, int Best, DateTime? Last) GetStats(int userId)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT COUNT(*), COALESCE(SUM(result = 'win'), 0), " +
                "COALESCE(MAX(score), 0), MAX(started_at) " +
                "FROM game_sessions WHERE user_id = @uid", conn);
            cmd.Parameters.AddWithValue("@uid", userId);

            using var reader = cmd.ExecuteReader();
            reader.Read();   // aggregate query always returns one row
            DateTime? last = reader.IsDBNull(3) ? null : reader.GetDateTime(3);
            return (Convert.ToInt32(reader.GetValue(0)),
                    Convert.ToInt32(reader.GetValue(1)),
                    Convert.ToInt32(reader.GetValue(2)),
                    last);
        }

        // Жители игры из таблицы enemies
        public static List<Enemy> LoadEnemies()
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT id, name, kind, max_hp, atk, def, reward_gold, reward_score, " +
                "hint, intro, talk_line1, talk_line2 FROM enemies ORDER BY id", conn);

            var list = new List<Enemy>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                int maxHp = reader.GetInt32(3);
                list.Add(new Enemy
                {
                    DbId = reader.GetInt32(0),
                    Name = reader.GetString(1),
                    Kind = reader.GetInt32(2),
                    MaxHp = maxHp,
                    Hp = maxHp,
                    Atk = reader.GetInt32(4),
                    Def = reader.GetInt32(5),
                    RewardGold = reader.GetInt32(6),
                    RewardScore = reader.GetInt32(7),
                    Hint = reader.GetString(8),
                    Intro = reader.GetString(9),
                    TalkLines = new[] { reader.GetString(10), reader.GetString(11) }
                });
            }
            return list;
        }

        // ---------- Достижения ----------

        // Выдаёт достижение. Возвращает его название, если игрок получил его впервые, иначе null
        public static string GrantAchievement(int userId, string code)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "INSERT IGNORE INTO user_achievements (user_id, achievement_id) " +
                "SELECT @uid, id FROM achievements WHERE code = @c", conn);
            cmd.Parameters.AddWithValue("@uid", userId);
            cmd.Parameters.AddWithValue("@c", code);
            if (cmd.ExecuteNonQuery() == 0) return null;   // уже было получено

            using var q = new MySqlCommand("SELECT title FROM achievements WHERE code = @c", conn);
            q.Parameters.AddWithValue("@c", code);
            return Convert.ToString(q.ExecuteScalar());
        }

        // Все достижения игры и отметка, получил ли их этот игрок
        public static List<(string Title, string Desc, bool Earned)> GetAchievements(int userId)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT a.title, a.description, ua.achievement_id IS NOT NULL " +
                "FROM achievements a " +
                "LEFT JOIN user_achievements ua ON ua.achievement_id = a.id AND ua.user_id = @uid " +
                "ORDER BY a.id", conn);
            cmd.Parameters.AddWithValue("@uid", userId);

            var list = new List<(string Title, string Desc, bool Earned)>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                list.Add((reader.GetString(0), reader.GetString(1), Convert.ToInt32(reader.GetValue(2)) != 0));
            return list;
        }

        // ---------- Магазины и инвентарь ----------

        // Ассортимент и цены магазина в здании building
        public static List<ShopItem> LoadShop(int building)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT i.code, i.title, s.price, i.heal " +
                "FROM shop_stock s JOIN items i ON i.id = s.item_id " +
                "WHERE s.building = @b ORDER BY i.id", conn);
            cmd.Parameters.AddWithValue("@b", building);

            var list = new List<ShopItem>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new ShopItem
                {
                    Code = reader.GetString(0),
                    Title = reader.GetString(1),
                    Price = reader.GetInt32(2),
                    Heal = reader.GetInt32(3)
                });
            }
            return list;
        }

        // Покупка в одной транзакции: запись в purchases и новое количество в user_items
        public static void RecordPurchase(int userId, string code, int building, int price, int quantityAfter)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            try
            {
                using (var log = new MySqlCommand(
                    "INSERT INTO purchases (user_id, item_id, building, price) " +
                    "SELECT @uid, id, @b, @p FROM items WHERE code = @c", conn, tx))
                {
                    log.Parameters.AddWithValue("@uid", userId);
                    log.Parameters.AddWithValue("@b", building);
                    log.Parameters.AddWithValue("@p", price);
                    log.Parameters.AddWithValue("@c", code);
                    log.ExecuteNonQuery();
                }
                SetQuantity(conn, tx, userId, code, quantityAfter);
                tx.Commit();
            }
            catch (MySqlException)
            {
                tx.Rollback();
                throw;
            }
        }

        // Текущий инвентарь игрока целиком (одна транзакция)
        public static void SetInventory(int userId, int pies, int cakes, int elixirs)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            try
            {
                SetQuantity(conn, tx, userId, "pie", pies);
                SetQuantity(conn, tx, userId, "cake", cakes);
                SetQuantity(conn, tx, userId, "elixir", elixirs);
                tx.Commit();
            }
            catch (MySqlException)
            {
                tx.Rollback();
                throw;
            }
        }

        static void SetQuantity(MySqlConnection conn, MySqlTransaction tx, int userId, string code, int quantity)
        {
            using var cmd = new MySqlCommand(
                "INSERT INTO user_items (user_id, item_id, quantity) " +
                "SELECT @uid, id, @q FROM items WHERE code = @c " +
                "ON DUPLICATE KEY UPDATE quantity = VALUES(quantity)", conn, tx);
            cmd.Parameters.AddWithValue("@uid", userId);
            cmd.Parameters.AddWithValue("@q", quantity);
            cmd.Parameters.AddWithValue("@c", code);
            cmd.ExecuteNonQuery();
        }

        public static List<Buff> LoadBuffs()
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT id, code, title, description, atk_bonus, def_bonus, regen, crit_chance " +
                "FROM buffs ORDER BY id", conn);

            var list = new List<Buff>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new Buff
                {
                    Id = reader.GetInt32(0),
                    Code = reader.GetString(1),
                    Title = reader.GetString(2),
                    Description = reader.GetString(3),
                    AtkBonus = reader.GetInt32(4),
                    DefBonus = reader.GetInt32(5),
                    Regen = reader.GetInt32(6),
                    CritChance = reader.GetInt32(7)
                });
            }
            return list;
        }

        public static bool HasSave(int userId)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand("SELECT COUNT(*) FROM saves WHERE user_id = @uid", conn);
            cmd.Parameters.AddWithValue("@uid", userId);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        // Одно сохранение на игрока: вставка или обновление
        public static void SaveGame(int userId, SaveData d)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "INSERT INTO saves (user_id, building, enemy_index, round_no, hp, gold, score, " +
                "pies, cakes, elixirs, killed_anyone, met_enemies, buffs) " +
                "VALUES (@uid, @b, @e, @r, @hp, @g, @s, @p, @c, @x, @k, @m, @bf) " +
                "ON DUPLICATE KEY UPDATE building = VALUES(building), enemy_index = VALUES(enemy_index), " +
                "round_no = VALUES(round_no), hp = VALUES(hp), gold = VALUES(gold), score = VALUES(score), " +
                "pies = VALUES(pies), cakes = VALUES(cakes), elixirs = VALUES(elixirs), killed_anyone = VALUES(killed_anyone), " +
                "met_enemies = VALUES(met_enemies), buffs = VALUES(buffs)", conn);
            cmd.Parameters.AddWithValue("@uid", userId);
            cmd.Parameters.AddWithValue("@b", d.Building);
            cmd.Parameters.AddWithValue("@e", d.EnemyIndex);
            cmd.Parameters.AddWithValue("@r", d.Round);
            cmd.Parameters.AddWithValue("@hp", d.Hp);
            cmd.Parameters.AddWithValue("@g", d.Gold);
            cmd.Parameters.AddWithValue("@s", d.Score);
            cmd.Parameters.AddWithValue("@p", d.Pies);
            cmd.Parameters.AddWithValue("@c", d.Cakes);
            cmd.Parameters.AddWithValue("@x", d.Elixirs);
            cmd.Parameters.AddWithValue("@k", d.KilledAnyone ? 1 : 0);
            cmd.Parameters.AddWithValue("@m", d.Met);
            cmd.Parameters.AddWithValue("@bf", d.Buffs);
            cmd.ExecuteNonQuery();
        }

        public static SaveData LoadSave(int userId)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand(
                "SELECT building, enemy_index, round_no, hp, gold, score, pies, cakes, elixirs, " +
                "killed_anyone, met_enemies, buffs FROM saves WHERE user_id = @uid", conn);
            cmd.Parameters.AddWithValue("@uid", userId);

            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            return new SaveData
            {
                Building = Convert.ToInt32(reader.GetValue(0)),
                EnemyIndex = Convert.ToInt32(reader.GetValue(1)),
                Round = Convert.ToInt32(reader.GetValue(2)),
                Hp = Convert.ToInt32(reader.GetValue(3)),
                Gold = Convert.ToInt32(reader.GetValue(4)),
                Score = Convert.ToInt32(reader.GetValue(5)),
                Pies = Convert.ToInt32(reader.GetValue(6)),
                Cakes = Convert.ToInt32(reader.GetValue(7)),
                Elixirs = Convert.ToInt32(reader.GetValue(8)),
                KilledAnyone = Convert.ToInt32(reader.GetValue(9)) != 0,
                Met = reader.GetString(10),
                Buffs = reader.GetString(11)
            };
        }

        public static void DeleteSave(int userId)
        {
            using var conn = new MySqlConnection(ConnectionString);
            conn.Open();
            using var cmd = new MySqlCommand("DELETE FROM saves WHERE user_id = @uid", conn);
            cmd.Parameters.AddWithValue("@uid", userId);
            cmd.ExecuteNonQuery();
        }
    }

    // Дар облаков (бафф): данные берутся из таблицы buffs
    public class Buff
    {
        public int Id;
        public string Code;
        public string Title;
        public string Description;
        public int AtkBonus;
        public int DefBonus;
        public int Regen;
        public int CritChance;
    }

    // Товар магазина: цена зависит от здания (таблица shop_stock)
    public class ShopItem
    {
        public string Code;
        public string Title;
        public int Price;
        public int Heal;
    }

    // Состояние партии для таблицы saves
    class SaveData
    {
        public int Building, EnemyIndex, Round, Hp, Gold, Score, Pies, Cakes, Elixirs;
        public bool KilledAnyone;
        public string Buffs = "";   // id полученных даров через запятую
        public string Met = "";   // id встреченных жителей через запятую
    }
}
