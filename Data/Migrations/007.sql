CREATE TABLE recipe_identity(code INTEGER PRIMARY KEY, product INTEGER NOT NULL UNIQUE REFERENCES product ON DELETE CASCADE);
INSERT INTO recipe_identity(product) SELECT product FROM version GROUP BY product ORDER BY min(id);
CREATE TRIGGER recipe_identity_new AFTER INSERT ON version
WHEN NOT EXISTS (SELECT 1 FROM recipe_identity WHERE product=NEW.product)
BEGIN INSERT INTO recipe_identity(product) VALUES(NEW.product); END;
PRAGMA user_version=7;
