CREATE EXTENSION IF NOT EXISTS vector;

CREATE TABLE IF NOT EXISTS chunks (
    id        serial PRIMARY KEY,
    source    text NOT NULL,
    content   text NOT NULL,
    embedding vector(1024) NOT NULL
);