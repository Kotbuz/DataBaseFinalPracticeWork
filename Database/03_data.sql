-- pgAdmin: заменить путь P:/Practice/DataBaseFinalPracticeWork/Database/Import/ во всех COPY
BEGIN;
SET LOCAL search_path = public;
SET LOCAL datestyle = 'ISO, DMY';

-- Только пустая база
DO $$
BEGIN
    IF current_database() <> 'chudo_obuv'
       OR EXISTS (SELECT FROM roles)
       OR EXISTS (SELECT FROM categories)
       OR EXISTS (SELECT FROM manufacturers)
       OR EXISTS (SELECT FROM sizes) THEN
        RAISE EXCEPTION 'Импорт отменён. Нужна пустая схема в chudo_obuv после 02_schema.sql.';
    END IF;
END $$;

-- Столбцы в порядке CSV
CREATE TEMP TABLE csv_users (
    row_no integer GENERATED ALWAYS AS IDENTITY,
    last_name text, first_name text, patronymic text, login text, role_name text
) ON COMMIT DROP;

CREATE TEMP TABLE csv_products (
    row_no integer GENERATED ALWAYS AS IDENTITY,
    category text, subcategory text, image_file text, product_name text,
    manufacturer text, description text, composition text, price numeric
) ON COMMIT DROP;

CREATE TEMP TABLE csv_stock (
    row_no integer GENERATED ALWAYS AS IDENTITY,
    product_name text, manufacturer text, size_value numeric, available integer
) ON COMMIT DROP;

CREATE TEMP TABLE csv_orders (
    order_id integer NOT NULL, order_date date, customer text, category text,
    product_name text, manufacturer text, size_value numeric, quantity integer, unit_price numeric
) ON COMMIT DROP;

-- Загрузка файлов
COPY csv_users (last_name, first_name, patronymic, login, role_name)
FROM 'P:/Practice/DataBaseFinalPracticeWork/Database/Import/Users_import.csv'
WITH (FORMAT CSV, HEADER TRUE, DELIMITER ';', ENCODING 'UTF8');

COPY csv_products (category, subcategory, image_file, product_name, manufacturer, description, composition, price)
FROM 'P:/Practice/DataBaseFinalPracticeWork/Database/Import/Products_import.csv'
WITH (FORMAT CSV, HEADER TRUE, DELIMITER ';', ENCODING 'UTF8');

COPY sizes (size_value)
FROM 'P:/Practice/DataBaseFinalPracticeWork/Database/Import/Sizes_import.csv'
WITH (FORMAT CSV, HEADER TRUE, DELIMITER ';', ENCODING 'UTF8');

COPY csv_stock (product_name, manufacturer, size_value, available)
FROM 'P:/Practice/DataBaseFinalPracticeWork/Database/Import/Stock_Items_import.csv'
WITH (FORMAT CSV, HEADER TRUE, DELIMITER ';', ENCODING 'UTF8');

COPY csv_orders (order_id, order_date, customer, category, product_name, manufacturer, size_value, quantity, unit_price)
FROM 'P:/Practice/DataBaseFinalPracticeWork/Database/Import/Orders_import.csv'
WITH (FORMAT CSV, HEADER TRUE, DELIMITER ';', ENCODING 'UTF8');

-- Лишние пробелы из Excel
UPDATE csv_products
SET product_name = trim(replace(product_name, chr(160), ' ')),
    description = trim(regexp_replace(replace(description, chr(160), ' '), '\s+', ' ', 'g')),
    composition = trim(regexp_replace(replace(composition, chr(160), ' '), '\s+', ' ', 'g'));

-- В двух файлах название сокращено
UPDATE csv_stock
SET product_name = 'Черные туфли в классическом стиле — база для деловых образов'
WHERE manufacturer = 'Барбари' AND product_name = 'Черные туфли в классическом стиле';

UPDATE csv_orders
SET product_name = 'Черные туфли в классическом стиле — база для деловых образов'
WHERE manufacturer = 'Барбари' AND product_name = 'Черные туфли в классическом стиле';

-- Справочники в порядке первого появления
INSERT INTO roles (name)
SELECT role_name FROM csv_users
GROUP BY role_name ORDER BY min(row_no);

INSERT INTO users (role_id, login, last_name, first_name, patronymic)
SELECT r.id, u.login, u.last_name, u.first_name, u.patronymic
FROM csv_users u
JOIN roles r ON r.name = u.role_name
ORDER BY u.row_no;

INSERT INTO categories (name)
SELECT category FROM csv_products
GROUP BY category ORDER BY min(row_no);

INSERT INTO subcategories (category_id, name)
SELECT c.id, p.subcategory
FROM csv_products p
JOIN categories c ON c.name = p.category
GROUP BY c.id, p.subcategory ORDER BY min(p.row_no);

INSERT INTO manufacturers (name)
SELECT manufacturer FROM csv_products
GROUP BY manufacturer ORDER BY min(row_no);

-- Модели
INSERT INTO products (subcategory_id, manufacturer_id, name, image_file, description, composition, price)
SELECT sc.id, m.id, p.product_name, p.image_file, p.description, p.composition, p.price
FROM csv_products p
JOIN categories c ON c.name = p.category
JOIN subcategories sc ON sc.category_id = c.id AND sc.name = p.subcategory
JOIN manufacturers m ON m.name = p.manufacturer
ORDER BY p.row_no;

-- Готовые остатки без повторного списания
INSERT INTO stock_items (product_id, size_id, available)
SELECT p.id, s.id, st.available
FROM csv_stock st
JOIN manufacturers m ON m.name = st.manufacturer
JOIN products p ON p.manufacturer_id = m.id AND p.name = st.product_name
JOIN sizes s ON s.size_value = st.size_value
ORDER BY st.row_no;

-- Один заказ на номер из CSV
INSERT INTO orders (id, customer_id, order_date) OVERRIDING SYSTEM VALUE
SELECT o.order_id, u.id, o.order_date
FROM (SELECT DISTINCT order_id, customer, order_date FROM csv_orders) o
LEFT JOIN users u ON concat_ws(' ', u.last_name, u.first_name, u.patronymic) = o.customer;

-- Цена на момент покупки
INSERT INTO order_items (order_id, stock_item_id, quantity, unit_price)
SELECT o.order_id, st.id, o.quantity, o.unit_price
FROM csv_orders o
JOIN manufacturers m ON m.name = o.manufacturer
JOIN products p ON p.manufacturer_id = m.id AND p.name = o.product_name
JOIN subcategories sc ON sc.id = p.subcategory_id
JOIN categories c ON c.id = sc.category_id AND c.name = o.category
JOIN sizes s ON s.size_value = o.size_value
JOIN stock_items st ON st.product_id = p.id AND st.size_id = s.id;

-- Проверка потерь при JOIN
DO $$
BEGIN
    IF (SELECT count(*) FROM users) <> (SELECT count(*) FROM csv_users)
       OR (SELECT count(*) FROM products) <> (SELECT count(*) FROM csv_products)
       OR (SELECT count(*) FROM stock_items) <> (SELECT count(*) FROM csv_stock)
       OR (SELECT count(*) FROM orders) <> (SELECT count(DISTINCT order_id) FROM csv_orders)
       OR (SELECT count(*) FROM order_items) <> (SELECT count(*) FROM csv_orders) THEN
        RAISE EXCEPTION 'Не все строки импортированы. Проверьте ФИО, модели, категории, производителей и размеры.';
    END IF;
END $$;

-- Следующий номер заказа
SELECT setval(pg_get_serial_sequence('orders', 'id'), max(id)) FROM orders;
COMMIT;
