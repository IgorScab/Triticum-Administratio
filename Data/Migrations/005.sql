ALTER TABLE component RENAME TO component_previous;
CREATE TABLE component(
 id INTEGER PRIMARY KEY, version INTEGER NOT NULL REFERENCES version,
 material INTEGER REFERENCES material, base INTEGER REFERENCES version, preparedProduct INTEGER REFERENCES product,
 qty INTEGER NOT NULL CHECK(qty>0), loss TEXT NOT NULL, flour INTEGER NOT NULL,
 stocked INTEGER NOT NULL DEFAULT 0 CHECK(stocked IN (0,1)),
 CHECK((material IS NOT NULL)+(base IS NOT NULL)+(preparedProduct IS NOT NULL)=1),
 CHECK((preparedProduct IS NULL OR stocked=1) AND (material IS NULL OR stocked=0))
);
INSERT INTO component(id,version,material,base,qty,loss,flour,stocked)
 SELECT id,version,material,base,qty,loss,flour,stocked FROM component_previous;
DROP TABLE component_previous;
CREATE INDEX component_version ON component(version);
PRAGMA user_version=5;
