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
    }
}
