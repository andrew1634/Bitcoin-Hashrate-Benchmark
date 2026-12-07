import assert from "node:assert/strict";
import test from "node:test";
import worker from "./worker.mjs";

class TestDatabase {
  entries = [];
  accounts = [];
  sessions = [];
  messages = [];
  nextMessageId = 1;
  query = "";
  boundValues = [];

  prepare(query) {
    this.query = query;
    return {
      bind: (...values) => {
        const run = async () => {
          this.boundValues = values;
          if (query.includes("INSERT INTO leaderboard_entries")) {
            const [
              id, cpuModel, architecture, source, benchmarkType, backend, hashes,
              elapsedSeconds, threadCount, hashesPerSecond, submittedAt
            ] = values;
            this.entries.push({
              id, cpuModel, architecture, source, benchmarkType, backend, hashes, elapsedSeconds,
              threadCount, hashesPerSecond, submittedAt, verificationStatus: "unverified"
            });
            return { success: true };
          }
          if (query.includes("INSERT INTO chat_accounts")) {
            const [id, displayName, normalizedName, passwordSalt, passwordHash, createdAt] = values;
            if (this.accounts.some((account) => account.normalizedName === normalizedName)) {
              return { meta: { changes: 0 } };
            }
            this.accounts.push({ id, displayName, normalizedName, passwordSalt, passwordHash, createdAt });
            return { meta: { changes: 1 } };
          }
          if (query.includes("INSERT INTO chat_sessions")) {
            const [tokenHash, accountId, expiresAt, createdAt] = values;
            this.sessions.push({ tokenHash, accountId, expiresAt, createdAt, isDeveloper: 0 });
            return { meta: { changes: 1 } };
          }
          if (query.includes("UPDATE chat_sessions SET is_developer")) {
            const session = this.sessions.find((entry) => entry.tokenHash === values[0]);
            if (session) session.isDeveloper = 1;
            return { meta: { changes: session ? 1 : 0 } };
          }
          if (query.includes("DELETE FROM chat_sessions")) {
            this.sessions = this.sessions.filter((session) => session.tokenHash !== values[0]);
            return { meta: { changes: 1 } };
          }
          if (query.includes("DELETE FROM chat_messages")) {
            const length = this.messages.length;
            this.messages = this.messages.filter((message) =>
              message.id !== values[0] || (values.length > 1 && message.accountId !== values[1]));
            return { meta: { changes: length - this.messages.length } };
          }
          if (query.includes("DELETE FROM chat_accounts")) {
            const accountId = values[0];
            const before = this.accounts.length;
            this.accounts = this.accounts.filter((account) => account.id !== accountId);
            this.sessions = this.sessions.filter((session) => session.accountId !== accountId);
            this.messages = this.messages.filter((message) => message.accountId !== accountId);
            return { meta: { changes: before - this.accounts.length } };
          }
          if (query.includes("INSERT INTO chat_messages")) {
            const [accountId, displayName, isDeveloper, body, createdAt] = values;
            const id = this.nextMessageId++;
            const message = { id, accountId, displayName, isDeveloper, body, createdAt };
            this.messages.push(message);
            return { meta: { changes: 1, last_row_id: id }, message };
          }
          return { success: true };
        };
        const all = async () => {
          this.boundValues = values;
          if (query.includes("FROM chat_messages")) {
            const hasCursor = query.includes("WHERE id > ?");
            const [afterId, limit] = hasCursor ? values : [null, values[0]];
            const rows = hasCursor
              ? this.messages.filter((message) => message.id > afterId)
              : [...this.messages].reverse();
            return {
              results: rows.slice(0, limit).map(({ id, displayName, isDeveloper, accountId, body, createdAt }) =>
                ({ id, displayName, isDeveloper, accountId, body, createdAt }))
            };
          }
          if (query.includes("ROW_NUMBER() OVER")) {
            assert.match(query, /ROW_NUMBER\(\) OVER/);
            assert.match(query, /LIMIT \?/);
            assert.match(query, /WHERE benchmark_type = \?/);
            const [benchmarkType, limit] = values;
            const matchingEntries = this.entries.filter((entry) => entry.benchmarkType === benchmarkType);
            const ordered = [...matchingEntries].sort((first, second) =>
              query.includes("submitted_at DESC, hashes_per_second DESC")
                ? second.submittedAt.localeCompare(first.submittedAt)
                  || second.hashesPerSecond - first.hashesPerSecond
                : second.hashesPerSecond - first.hashesPerSecond
                  || first.submittedAt.localeCompare(second.submittedAt));
            const categoryRanks = new Map();
            for (const entry of [...matchingEntries].sort((first, second) =>
              second.hashesPerSecond - first.hashesPerSecond
                || first.submittedAt.localeCompare(second.submittedAt))) {
              const category = `${entry.benchmarkType}:${entry.backend}:${entry.architecture}`;
              const rank = (categoryRanks.get(category) ?? 0) + 1;
              categoryRanks.set(category, rank);
              entry.categoryRank = rank;
            }
            return { results: ordered.slice(0, limit) };
          }
          return { results: [] };
        };
        const first = async () => {
          this.boundValues = values;
          if (query.includes("FROM chat_accounts")) {
            if (query.includes("WHERE id = ?")) {
              const account = this.accounts.find((entry) => entry.id === values[0]);
              return account
                ? { passwordSalt: account.passwordSalt, passwordHash: account.passwordHash }
                : null;
            }
            const account = this.accounts.find((entry) => entry.normalizedName === values[0]);
            if (!account) return null;
            return {
              id: account.id,
              displayName: account.displayName,
              passwordSalt: account.passwordSalt,
              passwordHash: account.passwordHash
            };
          }
          if (query.includes("FROM chat_sessions")) {
            const [tokenHash, now] = values;
            const session = this.sessions.find((entry) =>
              entry.tokenHash === tokenHash && entry.expiresAt > now);
            if (!session) return null;
            const account = this.accounts.find((entry) => entry.id === session.accountId);
            if (!account) return null;
            return {
              accountId: account.id,
              displayName: account.displayName,
              tokenHash: session.tokenHash,
              isDeveloper: session.isDeveloper
            };
          }
          return null;
        };
        return { all, first, run };
      }
    };
  }
}

function environment(db = new TestDatabase(), overrides = {}) {
  return {
    DB: db,
    SUBMISSION_LIMITER: { limit: async () => ({ success: true }) },
    ASSETS: { fetch: async () => new Response("benchmark page") },
    ...overrides
  };
}

function makeRequest(path, method = "GET", body) {
  return new Request(`https://benchmark.example${path}`, {
    method,
    headers: body === undefined ? undefined : { "content-type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body)
  });
}

function makeChatRequest(path, method = "GET", body, token) {
  const headers = {};
  if (body !== undefined) headers["content-type"] = "application/json";
  if (token) headers.authorization = `Bearer ${token}`;
  return new Request(`https://benchmark.example${path}`, {
    method,
    headers: Object.keys(headers).length > 0 ? headers : undefined,
    body: body === undefined ? undefined : JSON.stringify(body)
  });
}

const validChatAccount = {
  displayName: "Ada Lovelace",
  password: "a secure password 123"
};

const validSubmission = {
  cpuModel: "Example CPU",
  architecture: "ARM64",
  source: "browser",
  hashes: 12_000,
  elapsedSeconds: 10,
  threadCount: 4
};

test("serves static assets for non-API requests", async () => {
  const response = await worker.fetch(makeRequest("/"), environment());
  assert.equal(await response.text(), "benchmark page");
});

test("allows cross-origin preflight requests from local browser files", async () => {
  for (const endpoint of [
    "/api/submissions",
    "/api/developer-unlock",
    "/api/chat/register",
    "/api/chat/login",
    "/api/chat/messages"
  ]) {
    const request = new Request(`https://benchmark.example${endpoint}`, {
      method: "OPTIONS",
      headers: {
        Origin: "null",
        "Access-Control-Request-Method": "POST",
        "Access-Control-Request-Headers": "content-type"
      }
    });
    const response = await worker.fetch(request, environment());
    assert.equal(response.status, 204);
    assert.equal(response.headers.get("access-control-allow-origin"), "*");
    assert.match(response.headers.get("access-control-allow-methods"), /POST/);
    assert.match(response.headers.get("access-control-allow-methods"), /DELETE/);
    assert.match(response.headers.get("access-control-allow-headers"), /Content-Type/i);
    if (endpoint.startsWith("/api/chat/")) {
      assert.match(response.headers.get("access-control-allow-headers"), /Authorization/i);
    }
  }
});

test("validates developer codes without returning the configured code", async () => {
  const secret = "replacement-secret-code";
  const env = environment(new TestDatabase(), { DEVELOPER_UNLOCK_CODE: secret });
  const rejected = await worker.fetch(
    makeRequest("/api/developer-unlock", "POST", { code: "incorrect" }),
    env
  );
  assert.equal(rejected.status, 401);

  const accepted = await worker.fetch(
    makeRequest("/api/developer-unlock", "POST", { code: secret }),
    env
  );
  assert.equal(accepted.status, 200);
  assert.deepEqual(await accepted.json(), { unlocked: true });
});

test("fails closed when the developer unlock secret is missing or malformed", async () => {
  const missing = await worker.fetch(
    makeRequest("/api/developer-unlock", "POST", { code: "replacement-secret-code" }),
    environment()
  );
  assert.equal(missing.status, 503);

  const shortSecret = await worker.fetch(
    makeRequest("/api/developer-unlock", "POST", { code: "short" }),
    environment(new TestDatabase(), { DEVELOPER_UNLOCK_CODE: "short" })
  );
  assert.equal(shortSecret.status, 503);

  const malformed = await worker.fetch(
    makeRequest("/api/developer-unlock", "POST", { code: ["not", "a", "string"] }),
    environment(new TestDatabase(), { DEVELOPER_UNLOCK_CODE: "replacement-secret-code" })
  );
  assert.equal(malformed.status, 400);
});

test("rate limits developer code attempts independently from submissions", async () => {
  const limiterKeys = [];
  const env = environment(new TestDatabase(), {
    DEVELOPER_UNLOCK_CODE: "replacement-secret-code",
    SUBMISSION_LIMITER: {
      limit: async ({ key }) => {
        limiterKeys.push(key);
        return { success: false };
      }
    }
  });
  const response = await worker.fetch(
    makeRequest("/api/developer-unlock", "POST", { code: "incorrect" }),
    env
  );
  assert.equal(response.status, 429);
  assert.deepEqual(limiterKeys, ["developer-unlock:unknown"]);
});

test("limits the size of developer unlock requests", async () => {
  const request = new Request("https://benchmark.example/api/developer-unlock", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ code: "x".repeat(1100) })
  });
  const response = await worker.fetch(
    request,
    environment(new TestDatabase(), { DEVELOPER_UNLOCK_CODE: "replacement-secret-code" })
  );
  assert.equal(response.status, 413);
});

test("rejects malformed or out-of-range submissions", async () => {
  const db = new TestDatabase();
  for (const body of [
    { ...validSubmission, architecture: "riscv" },
    { ...validSubmission, hashes: -1 },
    { ...validSubmission, elapsedSeconds: 0.5 },
    { ...validSubmission, elapsedSeconds: 604_800.1 },
    { ...validSubmission, threadCount: 257 },
    { ...validSubmission, benchmarkType: "gpu", backend: "browser-webcrypto" },
    { ...validSubmission, benchmarkType: "asic", backend: "direct3d12" }
  ]) {
    const response = await worker.fetch(
      makeRequest("/api/submissions", "POST", body),
      environment(db)
    );
    assert.equal(response.status, 400);
  }
  assert.equal(db.entries.length, 0);
});

test("accepts a user-stopped run up to seven days long", async () => {
  const db = new TestDatabase();
  const response = await worker.fetch(
    makeRequest("/api/submissions", "POST", { ...validSubmission, elapsedSeconds: 604_800 }),
    environment(db)
  );
  assert.equal(response.status, 201);

  const rejected = await worker.fetch(
    makeRequest("/api/submissions", "POST", { ...validSubmission, elapsedSeconds: 604_801 }),
    environment(db)
  );
  assert.equal(rejected.status, 400);
});

test("stores accepted entries as unverified and timestamps them on the server", async () => {
  const db = new TestDatabase();
  const response = await worker.fetch(
    makeRequest("/api/submissions", "POST", validSubmission),
    environment(db)
  );
  const result = await response.json();
  assert.equal(response.status, 201);
  assert.equal(result.verificationStatus, "unverified");
  assert.ok(Number.isFinite(Date.parse(result.submittedAt)));
  assert.equal(db.entries.length, 1);
  assert.equal(db.entries[0].hashesPerSecond, 1_200);
  assert.equal(db.entries[0].benchmarkType, "cpu");
  assert.equal(db.entries[0].backend, "unknown");
});

test("keeps GPU leaderboard results separate from CPU results", async () => {
  const db = new TestDatabase();
  for (const submission of [
    { ...validSubmission, hashes: 12_000 },
    { ...validSubmission, benchmarkType: "gpu", backend: "webgpu", hashes: 120_000 },
    { ...validSubmission, benchmarkType: "gpu", backend: "webgl2", hashes: 240_000 },
    {
      ...validSubmission,
      source: "windows",
      architecture: "x64",
      benchmarkType: "gpu",
      backend: "direct3d12",
      hashes: 360_000
    }
  ]) {
    const response = await worker.fetch(
      makeRequest("/api/submissions", "POST", submission),
      environment(db)
    );
    assert.equal(response.status, 201);
  }

  const cpuResponse = await worker.fetch(
    makeRequest("/api/leaderboard?type=cpu"),
    environment(db)
  );
  const gpuResponse = await worker.fetch(
    makeRequest("/api/leaderboard?type=gpu"),
    environment(db)
  );
  const cpuEntries = (await cpuResponse.json()).entries;
  const gpuEntries = (await gpuResponse.json()).entries;

  assert.equal(cpuEntries.length, 1);
  assert.equal(cpuEntries[0].benchmarkType, "cpu");
  assert.equal(cpuEntries[0].categoryRank, 1);
  assert.equal(gpuEntries.length, 3);
  const webGpuEntry = gpuEntries.find((entry) => entry.backend === "webgpu");
  const webGlEntry = gpuEntries.find((entry) => entry.backend === "webgl2");
  const direct3dEntry = gpuEntries.find((entry) => entry.backend === "direct3d12");
  assert.equal(webGpuEntry.benchmarkType, "gpu");
  assert.equal(webGpuEntry.categoryRank, 1);
  assert.equal(webGlEntry.categoryRank, 1);
  assert.equal(direct3dEntry.categoryRank, 1);
});

test("ranks category leaders while returning results sorted by performance", async () => {
  const db = new TestDatabase();
  for (const submission of [
    validSubmission,
    { ...validSubmission, hashes: 18_000 },
    { ...validSubmission, architecture: "x64", hashes: 2_000 }
  ]) {
    const response = await worker.fetch(
      makeRequest("/api/submissions", "POST", submission),
      environment(db)
    );
    assert.equal(response.status, 201);
  }

  const response = await worker.fetch(
    makeRequest("/api/leaderboard?sort=performance"),
    environment(db)
  );
  const { entries } = await response.json();
  assert.deepEqual(entries.map((entry) => entry.hashesPerSecond), [1_800, 1_200, 200]);
  assert.deepEqual(entries.map((entry) => entry.categoryRank), [1, 2, 1]);
  assert.ok(entries.every((entry) => entry.verificationStatus === "unverified"));
});

test("returns a bounded leaderboard with a supported sort order", async () => {
  const db = new TestDatabase();
  const response = await worker.fetch(
    makeRequest("/api/leaderboard?sort=newest&limit=1000"),
    environment(db)
  );
  assert.equal(response.status, 200);
  assert.equal(response.headers.get("access-control-allow-origin"), "*");
  assert.deepEqual(await response.json(), { entries: [] });
  assert.match(db.query, /ORDER BY submitted_at DESC/);
  assert.deepEqual(db.boundValues, ["cpu", 100]);
});

test("rejects unsupported leaderboard benchmark types", async () => {
  const response = await worker.fetch(
    makeRequest("/api/leaderboard?type=asic"),
    environment()
  );
  assert.equal(response.status, 400);
});

test("caps oversized request bodies before parsing or writing", async () => {
  const db = new TestDatabase();
  const response = await worker.fetch(
    makeRequest("/api/submissions", "POST", { ...validSubmission, cpuModel: "x".repeat(5000) }),
    environment(db)
  );
  assert.equal(response.status, 413);
  assert.equal(db.entries.length, 0);
});

test("rate limits public submissions before writing to the database", async () => {
  const db = new TestDatabase();
  const env = environment(db);
  env.SUBMISSION_LIMITER.limit = async () => ({ success: false });
  const response = await worker.fetch(
    makeRequest("/api/submissions", "POST", validSubmission),
    env
  );
  assert.equal(response.status, 429);
  assert.equal(db.entries.length, 0);
});

test("registers accounts with hashed passwords and rejects duplicate or reserved display names", async () => {
  const db = new TestDatabase();
  const env = environment(db);
  const registered = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  const result = await registered.json();
  assert.equal(registered.status, 201);
  assert.equal(result.account.displayName, validChatAccount.displayName);
  assert.equal(result.account.isDeveloper, false);
  assert.equal(typeof result.token, "string");
  assert.equal(result.token.length, 43);
  assert.equal(db.accounts.length, 1);
  assert.notEqual(db.accounts[0].passwordHash, validChatAccount.password);
  assert.notEqual(db.accounts[0].passwordSalt, result.token);
  assert.equal(db.sessions.length, 1);
  assert.notEqual(db.sessions[0].tokenHash, result.token);

  const duplicate = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", {
      ...validChatAccount,
      displayName: "  ADA LOVELACE "
    }),
    env
  );
  assert.equal(duplicate.status, 409);

  const reserved = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", {
      ...validChatAccount,
      displayName: "Developer"
    }),
    env
  );
  assert.equal(reserved.status, 400);

  const weakPassword = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", {
      displayName: "Grace Hopper",
      password: "short"
    }),
    env
  );
  assert.equal(weakPassword.status, 400);
  assert.equal(db.accounts.length, 1);
});

test("logs in without revealing whether an account exists and supports session logout", async () => {
  const db = new TestDatabase();
  const env = environment(db);
  const registered = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  const original = await registered.json();

  const login = await worker.fetch(
    makeChatRequest("/api/chat/login", "POST", {
      displayName: "ada lovelace",
      password: validChatAccount.password
    }),
    env
  );
  const loggedIn = await login.json();
  assert.equal(login.status, 200);
  assert.equal(loggedIn.account.displayName, validChatAccount.displayName);
  assert.notEqual(loggedIn.token, original.token);

  const wrongPassword = await worker.fetch(
    makeChatRequest("/api/chat/login", "POST", {
      displayName: validChatAccount.displayName,
      password: "not the right password"
    }),
    env
  );
  const missingAccount = await worker.fetch(
    makeChatRequest("/api/chat/login", "POST", {
      displayName: "Missing Account",
      password: "not the right password"
    }),
    env
  );
  assert.equal(wrongPassword.status, 401);
  assert.equal(missingAccount.status, 401);
  assert.deepEqual(await wrongPassword.json(), await missingAccount.json());

  const me = await worker.fetch(makeChatRequest("/api/chat/me", "GET", undefined, loggedIn.token), env);
  assert.deepEqual(await me.json(), {
    account: { displayName: validChatAccount.displayName, isDeveloper: false }
  });
  const logout = await worker.fetch(
    makeChatRequest("/api/chat/logout", "POST", {}, loggedIn.token),
    env
  );
  assert.deepEqual(await logout.json(), { loggedOut: true });
  const afterLogout = await worker.fetch(
    makeChatRequest("/api/chat/me", "GET", undefined, loggedIn.token),
    env
  );
  assert.equal(afterLogout.status, 401);
  const noAuth = await worker.fetch(makeChatRequest("/api/chat/me"), env);
  assert.equal(noAuth.status, 401);
});

test("chat posts use server-side identity and developer status, with public bounded history", async () => {
  const db = new TestDatabase();
  const env = environment(db, { DEVELOPER_UNLOCK_CODE: "a-valid-developer-secret" });
  const registered = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  const user = await registered.json();
  const regularPost = await worker.fetch(
    makeChatRequest("/api/chat/messages", "POST", {
      body: "Hello from a regular account",
      displayName: "Developer",
      isDeveloper: true
    }, user.token),
    env
  );
  const regularMessage = (await regularPost.json()).message;
  assert.equal(regularPost.status, 201);
  assert.equal(regularMessage.displayName, validChatAccount.displayName);
  assert.equal(regularMessage.isDeveloper, false);

  const noAuth = await worker.fetch(
    makeChatRequest("/api/chat/messages", "POST", { body: "anonymous" }),
    env
  );
  assert.equal(noAuth.status, 401);
  const secondAccountResponse = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", {
      displayName: "Grace Hopper",
      password: "another secure password 456"
    }),
    env
  );
  const secondAccount = await secondAccountResponse.json();
  const nonDeveloperDelete = await worker.fetch(
    makeChatRequest("/api/chat/messages/1", "DELETE", undefined, secondAccount.token),
    env
  );
  assert.equal(nonDeveloperDelete.status, 404);

  const promoted = await worker.fetch(
    makeChatRequest("/api/chat/developer-role", "POST", { code: "a-valid-developer-secret" }, user.token),
    env
  );
  assert.deepEqual(await promoted.json(), {
    account: { displayName: validChatAccount.displayName, isDeveloper: true }
  });
  const developerPost = await worker.fetch(
    makeChatRequest("/api/chat/messages", "POST", { body: "Developer announcement" }, user.token),
    env
  );
  assert.equal(developerPost.status, 201);
  assert.equal((await developerPost.json()).message.displayName, "Developer");
  assert.equal(db.messages[1].isDeveloper, 1);

  const history = await worker.fetch(makeChatRequest("/api/chat/messages"), env);
  const messages = (await history.json()).messages;
  assert.deepEqual(messages.map((message) => message.id), [1, 2]);
  assert.equal(messages[0].displayName, validChatAccount.displayName);
  assert.equal(messages[1].displayName, "Developer");
  assert.equal(messages[1].isDeveloper, true);

  const updates = await worker.fetch(
    makeChatRequest("/api/chat/messages?after=1"),
    env
  );
  assert.deepEqual((await updates.json()).messages.map((message) => message.id), [2]);
  const deleted = await worker.fetch(
    makeChatRequest("/api/chat/messages/1", "DELETE", undefined, user.token),
    env
  );
  assert.deepEqual(await deleted.json(), { deleted: true });
  const afterDelete = await worker.fetch(makeChatRequest("/api/chat/messages"), env);
  assert.deepEqual((await afterDelete.json()).messages.map((message) => message.id), [2]);
  const missingMessage = await worker.fetch(
    makeChatRequest("/api/chat/messages/1", "DELETE", undefined, user.token),
    env
  );
  assert.equal(missingMessage.status, 404);
  const invalidCursor = await worker.fetch(makeChatRequest("/api/chat/messages?after=-1"), env);
  assert.equal(invalidCursor.status, 400);
});

test("chat rejects overlong and control-character messages without storing them", async () => {
  const db = new TestDatabase();
  const env = environment(db);
  const registered = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  const { token } = await registered.json();

  for (const body of ["", "x".repeat(1001), "hello\u0000world"]) {
    const response = await worker.fetch(
      makeChatRequest("/api/chat/messages", "POST", { body }, token),
      env
    );
    assert.equal(response.status, 400);
  }
  assert.equal(db.messages.length, 0);
});

test("developer chat identity is session-scoped and requires the configured secret", async () => {
  const db = new TestDatabase();
  const noSecretEnv = environment(db);
  const registered = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    noSecretEnv
  );
  const { token } = await registered.json();
  const unavailable = await worker.fetch(
    makeChatRequest("/api/chat/developer-role", "POST", { code: "a-valid-developer-secret" }, token),
    noSecretEnv
  );
  assert.equal(unavailable.status, 503);

  const env = environment(db, { DEVELOPER_UNLOCK_CODE: "a-valid-developer-secret" });
  const rejected = await worker.fetch(
    makeChatRequest("/api/chat/developer-role", "POST", { code: "incorrect" }, token),
    env
  );
  assert.equal(rejected.status, 401);
  const accepted = await worker.fetch(
    makeChatRequest("/api/chat/developer-role", "POST", { code: "a-valid-developer-secret" }, token),
    env
  );
  assert.equal(accepted.status, 200);
  assert.equal((await accepted.json()).account.isDeveloper, true);
  const loggedOut = await worker.fetch(
    makeChatRequest("/api/chat/logout", "POST", {}, token),
    env
  );
  assert.equal(loggedOut.status, 200);

  const secondLogin = await worker.fetch(
    makeChatRequest("/api/chat/login", "POST", validChatAccount),
    env
  );
  const newSession = await secondLogin.json();
  assert.equal(newSession.account.isDeveloper, false);
});

test("chat account and posting rate limits fail before database writes", async () => {
  const db = new TestDatabase();
  const env = environment(db, {
    SUBMISSION_LIMITER: { limit: async () => ({ success: false }) }
  });
  const register = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  assert.equal(register.status, 429);
  assert.equal(db.accounts.length, 0);
});

test("chat accounts can delete only their own messages", async () => {
  const db = new TestDatabase();
  const env = environment(db);
  const firstResponse = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  const first = await firstResponse.json();
  const secondResponse = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", {
      displayName: "Grace Hopper",
      password: "another secure password 456"
    }),
    env
  );
  const second = await secondResponse.json();
  await worker.fetch(
    makeChatRequest("/api/chat/messages", "POST", { body: "A private-to-me message" }, first.token),
    env
  );

  const forbidden = await worker.fetch(
    makeChatRequest("/api/chat/messages/1", "DELETE", undefined, second.token),
    env
  );
  assert.equal(forbidden.status, 404);
  const ownDelete = await worker.fetch(
    makeChatRequest("/api/chat/messages/1", "DELETE", undefined, first.token),
    env
  );
  assert.deepEqual(await ownDelete.json(), { deleted: true });
  assert.equal(db.messages.length, 0);
});

test("account deletion verifies the password and removes sessions and messages", async () => {
  const db = new TestDatabase();
  const env = environment(db);
  const registerResponse = await worker.fetch(
    makeChatRequest("/api/chat/register", "POST", validChatAccount),
    env
  );
  const { token } = await registerResponse.json();
  await worker.fetch(
    makeChatRequest("/api/chat/messages", "POST", { body: "Remove my account data" }, token),
    env
  );

  const wrongPassword = await worker.fetch(
    makeChatRequest("/api/chat/account", "DELETE", { password: "wrong password is here" }, token),
    env
  );
  assert.equal(wrongPassword.status, 401);
  assert.equal(db.accounts.length, 1);
  assert.equal(db.messages.length, 1);

  const deletion = await worker.fetch(
    makeChatRequest("/api/chat/account", "DELETE", { password: validChatAccount.password }, token),
    env
  );
  assert.deepEqual(await deletion.json(), { deleted: true });
  assert.equal(db.accounts.length, 0);
  assert.equal(db.sessions.length, 0);
  assert.equal(db.messages.length, 0);
  const accountLookup = await worker.fetch(
    makeChatRequest("/api/chat/me", "GET", undefined, token),
    env
  );
  assert.equal(accountLookup.status, 401);
});
