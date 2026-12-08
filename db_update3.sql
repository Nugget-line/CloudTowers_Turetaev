USE game_db;

-- Дары облаков (баффы) — содержимое игры в базе
CREATE TABLE buffs (
  id INT AUTO_INCREMENT PRIMARY KEY,
  code VARCHAR(20) NOT NULL UNIQUE,
  title VARCHAR(50) NOT NULL,
  description VARCHAR(100) NOT NULL,
  atk_bonus INT NOT NULL DEFAULT 0,     -- добавка к урону
  def_bonus INT NOT NULL DEFAULT 0,     -- добавка к защите
  regen INT NOT NULL DEFAULT 0,         -- лечение каждый раунд
  crit_chance INT NOT NULL DEFAULT 0    -- шанс крита, %
);

INSERT INTO buffs (id, code, title, description, atk_bonus, def_bonus, regen, crit_chance) VALUES
(1, 'power',  'Сила бури',        '+3 к урону',          3, 0, 0, 0),
(2, 'shield', 'Облачный щит',     '+2 к защите',         0, 2, 0, 0),
(3, 'regen',  'Рассветный ветер', '+3 HP каждый раунд',  0, 0, 3, 0),
(4, 'luck',   'Удача грозы',      '+25% к шансу крита',  0, 0, 0, 25);

-- Полученные дары сохраняются вместе с партией
ALTER TABLE saves ADD COLUMN buffs VARCHAR(30) NOT NULL DEFAULT '';

-- Новые виды жителей (свои спрайты): 6 заяц, 7 медуза, 8 молниевая сова, 9 ёж
UPDATE enemies SET kind = 6 WHERE id = 7;
UPDATE enemies SET kind = 7 WHERE id = 8;
UPDATE enemies SET kind = 8 WHERE id = 9;
UPDATE enemies SET kind = 9 WHERE id = 10;

-- Новые достижения
INSERT INTO achievements (id, code, title, description) VALUES
(8, 'crit',    'Меткий удар',     'Нанести критический удар'),
(9, 'blessed', 'Благословлённый', 'Получить два дара облаков');
