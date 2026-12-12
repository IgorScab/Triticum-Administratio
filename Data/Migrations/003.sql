ALTER TABLE equipment ADD COLUMN active INTEGER NOT NULL DEFAULT 1 CHECK(active IN (0,1));
PRAGMA user_version=3;
