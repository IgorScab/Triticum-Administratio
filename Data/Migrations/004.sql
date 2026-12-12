ALTER TABLE version ADD COLUMN preparation TEXT NOT NULL DEFAULT '';
ALTER TABLE component ADD COLUMN stocked INTEGER NOT NULL DEFAULT 0 CHECK(stocked IN (0,1) AND (stocked=0 OR base IS NOT NULL));
ALTER TABLE finishedmove ADD COLUMN consumedBy INTEGER REFERENCES batch;
UPDATE preference SET value='#641E32' WHERE key='accent' AND upper(value)='#164A5B';
PRAGMA user_version=4;
