-- Stands in for the Chinook sample database of the copied test, which reads the first album title only.
CREATE DATABASE chinook_auto_increment;

\connect chinook_auto_increment

CREATE TABLE album (album_id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY, title text NOT NULL);

INSERT INTO album (title) VALUES ('For Those About To Rock We Salute You');
