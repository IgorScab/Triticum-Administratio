ALTER TABLE component ADD COLUMN grams TEXT;
ALTER TABLE component ADD COLUMN gramsPerUnit TEXT CHECK ((grams IS NULL) = (gramsPerUnit IS NULL));
PRAGMA user_version=6;
