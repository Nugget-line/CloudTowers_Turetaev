USE game_db;

-- Эликсир для магазина Грозовой башни
ALTER TABLE saves ADD COLUMN elixirs INT NOT NULL DEFAULT 0;

INSERT INTO items (id, code, title, price, heal) VALUES
(3, 'elixir', 'Громовой эликсир', 45, 100);

-- Разные магазины: что и за сколько продаётся в каждом здании
CREATE TABLE shop_stock (
  building INT NOT NULL,            -- 0 «Нижние облака», 1 «Грозовая башня»
  item_id INT NOT NULL,
  price INT NOT NULL,
  PRIMARY KEY (building, item_id),
  FOREIGN KEY (item_id) REFERENCES items(id)
);

INSERT INTO shop_stock (building, item_id, price) VALUES
(0, 1, 10),   -- Нижние облака: пирог
(0, 2, 25),   -- Нижние облака: торт
(1, 1, 14),   -- Грозовая башня: пирог (дороже)
(1, 3, 45);   -- Грозовая башня: громовой эликсир

-- История покупок (пишется в транзакции вместе с user_items)
CREATE TABLE purchases (
  id INT AUTO_INCREMENT PRIMARY KEY,
  user_id INT NOT NULL,
  item_id INT NOT NULL,
  building INT NOT NULL,
  price INT NOT NULL,
  bought_at DATETIME DEFAULT CURRENT_TIMESTAMP,
  FOREIGN KEY (user_id) REFERENCES users(id),
  FOREIGN KEY (item_id) REFERENCES items(id)
);

-- Достижения: уточнены условия и добавлены два новых
UPDATE achievements SET description = 'Одолеть Короля Бури ударами' WHERE code = 'storm_king';
UPDATE achievements SET description = 'Накопить 60 золота' WHERE code = 'rich';

INSERT INTO achievements (id, code, title, description) VALUES
(6, 'merchant', 'Грозовой торговец', 'Купить громовой эликсир'),
(7, 'diplomat', 'Дипломат', 'Пощадить жителя');
