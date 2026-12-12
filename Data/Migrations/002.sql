CREATE TABLE material_supplier(material INTEGER NOT NULL REFERENCES material,supplier INTEGER NOT NULL REFERENCES party,commercial TEXT NOT NULL,PRIMARY KEY(material,supplier));
CREATE TABLE attachment(journal INTEGER PRIMARY KEY REFERENCES journal,name TEXT NOT NULL,content BLOB NOT NULL);
CREATE TABLE laborblock(id INTEGER PRIMARY KEY,batch INTEGER NOT NULL REFERENCES batch,kind TEXT NOT NULL CHECK(kind IN ('Ativo','Passivo')),start TEXT NOT NULL,end TEXT NOT NULL,CHECK(start<end));
CREATE INDEX laborblock_interval ON laborblock(start,end);
CREATE TABLE adjustment(id INTEGER PRIMARY KEY,event INTEGER NOT NULL REFERENCES audit,entity TEXT NOT NULL,record INTEGER NOT NULL,before TEXT NOT NULL,after TEXT NOT NULL);
PRAGMA user_version=2;
