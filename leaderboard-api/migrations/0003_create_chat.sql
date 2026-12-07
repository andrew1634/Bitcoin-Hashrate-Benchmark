CREATE TABLE chat_accounts (
    id TEXT PRIMARY KEY NOT NULL,
    display_name TEXT NOT NULL,
    normalized_name TEXT NOT NULL UNIQUE,
    password_salt TEXT NOT NULL,
    password_hash TEXT NOT NULL,
    created_at TEXT NOT NULL
);

CREATE TABLE chat_sessions (
    token_hash TEXT PRIMARY KEY NOT NULL,
    account_id TEXT NOT NULL REFERENCES chat_accounts(id) ON DELETE CASCADE,
    expires_at TEXT NOT NULL,
    is_developer INTEGER NOT NULL DEFAULT 0 CHECK (is_developer IN (0, 1)),
    created_at TEXT NOT NULL
);

CREATE INDEX chat_sessions_by_expiration
    ON chat_sessions (expires_at);

CREATE TABLE chat_messages (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    account_id TEXT NOT NULL REFERENCES chat_accounts(id) ON DELETE CASCADE,
    display_name TEXT NOT NULL,
    is_developer INTEGER NOT NULL CHECK (is_developer IN (0, 1)),
    body TEXT NOT NULL CHECK (length(body) BETWEEN 1 AND 1000),
    created_at TEXT NOT NULL
);

CREATE INDEX chat_messages_by_created_at
    ON chat_messages (id DESC);
