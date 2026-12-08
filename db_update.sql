USE game_db;

-- ===== Часть C: контент игры (жители и предметы) =====
CREATE TABLE IF NOT EXISTS enemies (
  id INT AUTO_INCREMENT PRIMARY KEY,
  name VARCHAR(50) NOT NULL UNIQUE,
  kind INT NOT NULL,                 -- как рисовать: 0 кот, 1 голубь, 2 босс, 3 лиса, 4 филин, 5 слизень
  max_hp INT NOT NULL,
  atk INT NOT NULL,
  def INT NOT NULL,
  reward_gold INT NOT NULL,
  reward_score INT NOT NULL,
  hint VARCHAR(100) NOT NULL,        -- подсказка на развилке
  intro VARCHAR(200) NOT NULL,       -- фраза в начале боя
  talk_line1 VARCHAR(200) NOT NULL,  -- первый разговор
  talk_line2 VARCHAR(200) NOT NULL,  -- второй разговор (после него можно пощадить)
  building INT NOT NULL DEFAULT 0,   -- 0 «Нижние облака», 1 «Грозовая башня»
  is_boss TINYINT(1) NOT NULL DEFAULT 0
);

INSERT INTO enemies (id, name, kind, max_hp, atk, def, reward_gold, reward_score, hint, intro, talk_line1, talk_line2, building, is_boss) VALUES
(1, 'Облачный кот', 0, 30, 8, 0, 10, 20, 'слышно мурлыканье',
    '* Облачный кот выпрыгивает из тумана!',
    '* Ты почесал кота за ухом. Он мурлычет.',
    '* Кот щурится. Ему больше не хочется драться.', 0, 0),
(2, 'Громовой голубь', 1, 40, 10, 1, 15, 30, 'сердитое курлыканье',
    '* Громовой голубь сердито курлычет.',
    '* Ты предложил крошки. Голубь задумался.',
    '* Голубь успокоился и чистит перья.', 0, 0),
(3, 'Туманная лиса', 3, 35, 9, 0, 12, 25, 'шорох в тумане',
    '* Из тумана выскальзывает Туманная лиса!',
    '* Ты похвалил её пушистый хвост. Лиса довольно фыркает.',
    '* Лиса садится рядом. Драться ей уже неинтересно.', 0, 0),
(4, 'Ветряной филин', 4, 45, 11, 1, 18, 35, 'низкое уханье',
    '* Ветряной филин расправляет крылья и ухает.',
    '* Ты спросил, который час. Филин важно задумался.',
    '* Филин решил, что ты вежливый путник.', 0, 0),
(5, 'Облачный слизень', 5, 25, 7, 0, 10, 20, 'тихое бульканье',
    '* Облачный слизень булькает и ползёт к тебе.',
    '* Ты улыбнулся слизню. Он забулькал веселее.',
    '* Слизень растёкся лужицей — драться он не хочет.', 0, 0),
(6, 'Король Бури', 2, 80, 14, 2, 50, 100, 'гремит гром',
    '* Король Бури заслоняет небо. Гремит гром!',
    '* Ты сказал, что просто хочешь подняться выше. Король хмурится.',
    '* Король Бури вздыхает. Ему тоже надоели грозы.', 1, 1),
(7, 'Снежный заяц', 0, 28, 8, 0, 11, 22, 'быстрый топот',
    '* Снежный заяц выпрыгивает из облака!',
    '* Ты протянул морковку. Заяц принюхался.',
    '* Заяц доволен и прижал уши. Драться он не хочет.', 0, 0),
(8, 'Дождевая медуза', 5, 32, 9, 0, 13, 26, 'тихий звон капель',
    '* Дождевая медуза плывёт по воздуху и звенит.',
    '* Ты спел ей песенку. Медуза засветилась.',
    '* Медуза плавно закружилась. Ей больше не до драки.', 0, 0),
(9, 'Молниевая сова', 4, 50, 12, 2, 20, 40, 'треск в воздухе',
    '* Молниевая сова срывается с грозового карниза!',
    '* Ты поклонился. Сова склонила голову.',
    '* Сова решила, что ты не враг, и убрала молнии.', 1, 0),
(10, 'Градовый ёж', 0, 38, 10, 3, 16, 32, 'стук льдинок',
    '* Градовый ёж катится к тебе, гремя льдинками.',
    '* Ты сказал, что не причинишь вреда. Ёж замер.',
    '* Ёж расправил иголки и успокоился.', 1, 0);

CREATE TABLE IF NOT EXISTS items (
  id INT AUTO_INCREMENT PRIMARY KEY,
  code VARCHAR(20) NOT NULL UNIQUE,
  title VARCHAR(50) NOT NULL,
  price INT NOT NULL,
  heal INT NOT NULL
);

INSERT INTO items (id, code, title, price, heal) VALUES
(1, 'pie',  'Пирог', 10, 30),
(2, 'cake', 'Торт со вкусом пельменей', 25, 60);

-- ===== Часть D: сохранение прогресса (одно на игрока) =====
CREATE TABLE IF NOT EXISTS saves (
  user_id INT PRIMARY KEY,
  building INT NOT NULL,
  enemy_index INT NOT NULL,
  round_no INT NOT NULL,
  hp INT NOT NULL,
  gold INT NOT NULL,
  score INT NOT NULL,
  pies INT NOT NULL,
  cakes INT NOT NULL,
  killed_anyone TINYINT(1) NOT NULL,
  met_enemies VARCHAR(50) NOT NULL DEFAULT '',   -- id уже встреченных жителей через запятую
  saved_at DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  FOREIGN KEY (user_id) REFERENCES users(id)
);
-- Сохранение при выходе: INSERT INTO saves (...) VALUES (...) ON DUPLICATE KEY UPDATE ...

-- ===== Часть E: инвентарь и достижения (многие-ко-многим) =====
CREATE TABLE IF NOT EXISTS user_items (
  user_id INT NOT NULL,
  item_id INT NOT NULL,
  quantity INT NOT NULL DEFAULT 0,
  PRIMARY KEY (user_id, item_id),
  FOREIGN KEY (user_id) REFERENCES users(id),
  FOREIGN KEY (item_id) REFERENCES items(id)
);

CREATE TABLE IF NOT EXISTS achievements (
  id INT AUTO_INCREMENT PRIMARY KEY,
  code VARCHAR(30) NOT NULL UNIQUE,
  title VARCHAR(60) NOT NULL,
  description VARCHAR(200) NOT NULL
);

INSERT INTO achievements (id, code, title, description) VALUES
(1, 'first_win',   'Первая победа',      'Пройти игру до конца'),
(2, 'peaceful',    'Миротворец',         'Победить, никого не убив'),
(3, 'storm_king',  'Покоритель бури',    'Победить Короля Бури'),
(4, 'rich',        'Богач',              'Накопить 100 золота'),
(5, 'cake_lover',  'Любитель пельменей', 'Съесть торт со вкусом пельменей');

CREATE TABLE IF NOT EXISTS user_achievements (
  user_id INT NOT NULL,
  achievement_id INT NOT NULL,
  earned_at DATETIME DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (user_id, achievement_id),
  FOREIGN KEY (user_id) REFERENCES users(id),
  FOREIGN KEY (achievement_id) REFERENCES achievements(id)
);

-- ===== Часть F: обслуживание базы =====
CREATE INDEX idx_sessions_score_user ON game_sessions (score, user_id);

CREATE OR REPLACE VIEW v_top_players AS
SELECT u.username, MAX(s.score) AS best, COUNT(*) AS games
FROM users u
JOIN game_sessions s ON s.user_id = u.id
WHERE s.ended_at IS NOT NULL
GROUP BY u.id, u.username
ORDER BY best DESC;

DROP PROCEDURE IF EXISTS GetTopPlayers;
DELIMITER //
CREATE PROCEDURE GetTopPlayers(IN p_difficulty VARCHAR(10))
BEGIN
  SELECT u.username, MAX(s.score) AS best
  FROM users u
  JOIN game_sessions s ON s.user_id = u.id
  WHERE s.ended_at IS NOT NULL
    AND (p_difficulty IS NULL OR s.difficulty = p_difficulty)
  GROUP BY u.id, u.username
  ORDER BY best DESC
  LIMIT 5;
END //
DELIMITER ;

-- ===== Права для game_app =====
GRANT DELETE ON game_db.saves TO 'game_app'@'localhost';       -- сохранение удаляется после победы/поражения
GRANT DELETE ON game_db.user_items TO 'game_app'@'localhost';
GRANT EXECUTE ON PROCEDURE game_db.GetTopPlayers TO 'game_app'@'localhost';
