CREATE DATABASE game_db;
USE game_db;

CREATE TABLE users (
  id INT AUTO_INCREMENT PRIMARY KEY,
  username VARCHAR(50) NOT NULL UNIQUE,
  password_hash CHAR(64) NOT NULL,
  created_at DATETIME DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE game_sessions (
  id INT AUTO_INCREMENT PRIMARY KEY,
  user_id INT NOT NULL,
  started_at DATETIME DEFAULT CURRENT_TIMESTAMP,
  ended_at DATETIME NULL,
  score INT DEFAULT 0,
  result VARCHAR(10),       -- 'win', 'lose', 'quit'
  difficulty VARCHAR(10),   -- 'easy', 'normal', 'hard'
  FOREIGN KEY (user_id) REFERENCES users(id)
);

CREATE USER 'game_app'@'localhost' IDENTIFIED BY 'game123';
GRANT SELECT, INSERT, UPDATE ON game_db.* TO 'game_app'@'localhost';
