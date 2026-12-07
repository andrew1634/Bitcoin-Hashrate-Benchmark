const architectures = new Set(["ARM64", "ARM32", "x64", "x86", "Other", "Unknown"]);
const sources = new Set(["browser", "windows"]);
const benchmarkTypes = new Set(["cpu", "gpu"]);
const backendsByType = {
  cpu: new Set(["unknown", "browser-webcrypto", "windows-sha256"]),
  gpu: new Set(["webgpu", "webgl2", "direct3d12"])
};
const maxEntries = 100;
const maxModelLength = 100;
const maxElapsedSeconds = 604_800;
const chatMessageLimit = 100;
const chatMessageMaxLength = 1000;
const chatSessionLifetimeMs = 30 * 24 * 60 * 60 * 1000;
const chatPasswordIterations = 120_000;
const corsHeaders = {
  "access-control-allow-origin": "*",
  "access-control-allow-methods": "DELETE, GET, POST, OPTIONS",
  "access-control-allow-headers": "Accept, Authorization, Content-Type",
  "access-control-max-age": "86400"
};

function respond(body, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: {
      "content-type": "application/json; charset=utf-8",
      "cache-control": "no-store",
      "x-content-type-options": "nosniff",
      ...corsHeaders
    }
  });
}

function error(message, status) {
  return respond({ error: message }, status);
}

function normalizeSubmission(value) {
  if (!value || typeof value !== "object" || Array.isArray(value)) {
    return { error: "The submission must be a JSON object." };
  }

  const {
    cpuModel, architecture, source, hashes, elapsedSeconds, threadCount
  } = value;
  const benchmarkType = value.benchmarkType ?? "cpu";
  const backend = value.backend ?? "unknown";
  if (typeof cpuModel !== "string" || cpuModel.trim().length > maxModelLength) {
    return { error: `Device model must be a string no longer than ${maxModelLength} characters.` };
  }
  if ([...cpuModel].some((character) => character.charCodeAt(0) < 32)) {
    return { error: "Device model cannot contain control characters." };
  }
  if (!architectures.has(architecture)) {
    return { error: "Architecture is not supported." };
  }
  if (!sources.has(source)) {
    return { error: "Submission source is not supported." };
  }
  if (!benchmarkTypes.has(benchmarkType)) {
    return { error: "Benchmark type is not supported." };
  }
  if (!backendsByType[benchmarkType].has(backend)) {
    return { error: "Benchmark backend is not supported for this benchmark type." };
  }
  if (!Number.isSafeInteger(hashes) || hashes < 1) {
    return { error: "Hashes must be a positive whole number." };
  }
  if (!Number.isFinite(elapsedSeconds) || elapsedSeconds < 1 || elapsedSeconds > maxElapsedSeconds) {
    return { error: `Elapsed time must be between 1 and ${maxElapsedSeconds} seconds.` };
  }
  if (!Number.isSafeInteger(threadCount) || threadCount < 1 || threadCount > 256) {
    return { error: "Thread count must be between 1 and 256." };
  }

  const hashesPerSecond = hashes / elapsedSeconds;
  if (!Number.isFinite(hashesPerSecond) || hashesPerSecond > 1_000_000_000) {
    return { error: "The calculated hashrate is outside the accepted range." };
  }

  return {
    submission: {
      cpuModel: cpuModel.trim() || "Unreported",
      architecture,
      source,
      benchmarkType,
      backend,
      hashes,
      elapsedSeconds,
      threadCount,
      hashesPerSecond
    }
  };
}

async function readLimitedBody(request, maxBytes) {
  const reader = request.body?.getReader();
  if (!reader) return "";

  const chunks = [];
  let totalBytes = 0;
  while (true) {
    const { done, value } = await reader.read();
    if (done) break;
    totalBytes += value.byteLength;
    if (totalBytes > maxBytes) {
      await reader.cancel();
      return null;
    }
    chunks.push(value);
  }

  const body = new Uint8Array(totalBytes);
  let offset = 0;
  for (const chunk of chunks) {
    body.set(chunk, offset);
    offset += chunk.byteLength;
  }
  return new TextDecoder("utf-8", { fatal: true }).decode(body);
}

function hashesMatch(first, second) {
  if (first.byteLength !== second.byteLength) return false;
  let difference = 0;
  for (let index = 0; index < first.byteLength; index++) {
    difference |= first[index] ^ second[index];
  }
  return difference === 0;
}

function bytesToHex(bytes) {
  return Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("");
}

function hexToBytes(value) {
  if (typeof value !== "string" || !/^(?:[0-9a-f]{2})+$/i.test(value)) return new Uint8Array();
  return Uint8Array.from(value.match(/.{2}/g), (byte) => Number.parseInt(byte, 16));
}

async function sha256(value) {
  return new Uint8Array(await crypto.subtle.digest("SHA-256", value));
}

function encodeBase64Url(bytes) {
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary).replaceAll("+", "-").replaceAll("/", "_").replace(/=+$/u, "");
}

async function derivePasswordHash(password, salt) {
  const key = await crypto.subtle.importKey(
    "raw",
    new TextEncoder().encode(password),
    "PBKDF2",
    false,
    ["deriveBits"]
  );
  const bits = await crypto.subtle.deriveBits({
    name: "PBKDF2",
    salt,
    iterations: chatPasswordIterations,
    hash: "SHA-256"
  }, key, 256);
  return new Uint8Array(bits);
}

async function readJsonBody(request, maxBytes) {
  let body;
  try {
    body = await readLimitedBody(request, maxBytes);
  } catch {
    return { response: error("Request body must be valid UTF-8.", 400) };
  }
  if (body === null) return { response: error("Request body is too large.", 413) };

  try {
    const value = JSON.parse(body);
    if (!value || typeof value !== "object" || Array.isArray(value)) {
      return { response: error("Request body must be a JSON object.", 400) };
    }
    return { value };
  } catch {
    return { response: error("Request body must be valid JSON.", 400) };
  }
}

function getClientIp(request) {
  return request.headers.get("CF-Connecting-IP") ?? "unknown";
}

async function checkChatRateLimit(env, key, message) {
  const { success } = await env.SUBMISSION_LIMITER.limit({ key });
  return success ? null : error(message, 429);
}

async function createChatSession(env, accountId) {
  const token = encodeBase64Url(crypto.getRandomValues(new Uint8Array(32)));
  const tokenHash = bytesToHex(await sha256(new TextEncoder().encode(token)));
  const createdAt = new Date();
  const expiresAt = new Date(createdAt.getTime() + chatSessionLifetimeMs).toISOString();
  await env.DB.prepare(`
    INSERT INTO chat_sessions (token_hash, account_id, expires_at, created_at)
    VALUES (?, ?, ?, ?)
  `).bind(tokenHash, accountId, expiresAt, createdAt.toISOString()).run();
  return { token, tokenHash, expiresAt };
}

async function authenticateChatSession(request, db) {
  const authorization = request.headers.get("Authorization");
  const match = authorization?.match(/^Bearer ([A-Za-z0-9_-]{40,64})$/u);
  if (!match) return null;

  const tokenHash = bytesToHex(await sha256(new TextEncoder().encode(match[1])));
  const row = await db.prepare(`
    SELECT a.id AS accountId, a.display_name AS displayName,
      s.token_hash AS tokenHash, s.is_developer AS isDeveloper
    FROM chat_sessions s
    JOIN chat_accounts a ON a.id = s.account_id
    WHERE s.token_hash = ? AND s.expires_at > ?
  `).bind(tokenHash, new Date().toISOString()).first();
  return row ? { ...row, isDeveloper: row.isDeveloper === 1 } : null;
}

function normalizeChatDisplayName(value) {
  if (typeof value !== "string") return null;
  const displayName = value.normalize("NFKC").trim();
  if ([...displayName].length < 3 || [...displayName].length > 24
    || !/^[\p{L}\p{N} _-]+$/u.test(displayName)) {
    return null;
  }
  const normalizedName = displayName.toLocaleLowerCase("en-US");
  if (normalizedName === "developer") return null;
  return {
    displayName,
    normalizedName
  };
}

function isValidChatPassword(value) {
  return typeof value === "string" && value.length >= 12 && value.length <= 128;
}

async function registerChatAccount(request, env) {
  const limited = await checkChatRateLimit(
    env,
    `chat-register:${getClientIp(request)}`,
    "Too many account requests. Please wait a minute and try again."
  );
  if (limited) return limited;

  const parsed = await readJsonBody(request, 2048);
  if (parsed.response) return parsed.response;
  const accountName = normalizeChatDisplayName(parsed.value.displayName);
  if (!accountName) {
    return error("Display name must be 3–24 letters, numbers, spaces, underscores, or hyphens.", 400);
  }
  if (!isValidChatPassword(parsed.value.password)) {
    return error("Password must be between 12 and 128 characters.", 400);
  }

  const salt = crypto.getRandomValues(new Uint8Array(16));
  const passwordHash = await derivePasswordHash(parsed.value.password, salt);
  const accountId = crypto.randomUUID();
  const createdAt = new Date().toISOString();
  const insert = await env.DB.prepare(`
    INSERT INTO chat_accounts (
      id, display_name, normalized_name, password_salt, password_hash, created_at
    ) VALUES (?, ?, ?, ?, ?, ?)
    ON CONFLICT(normalized_name) DO NOTHING
  `).bind(
    accountId,
    accountName.displayName,
    accountName.normalizedName,
    bytesToHex(salt),
    bytesToHex(passwordHash),
    createdAt
  ).run();
  if (insert.meta?.changes === 0) return error("That display name is already registered.", 409);

  const session = await createChatSession(env, accountId);
  return respond({
    token: session.token,
    expiresAt: session.expiresAt,
    account: { displayName: accountName.displayName, isDeveloper: false }
  }, 201);
}

async function loginChatAccount(request, env) {
  const parsed = await readJsonBody(request, 2048);
  if (parsed.response) return parsed.response;
  const accountName = normalizeChatDisplayName(parsed.value.displayName);
  if (!accountName || !isValidChatPassword(parsed.value.password)) {
    return error("Display name or password was not accepted.", 401);
  }

  const limited = await checkChatRateLimit(
    env,
    `chat-login:${getClientIp(request)}`,
    "Too many sign-in attempts. Please wait a minute and try again."
  );
  if (limited) return limited;

  const account = await env.DB.prepare(`
    SELECT id, display_name AS displayName, password_salt AS passwordSalt,
      password_hash AS passwordHash
    FROM chat_accounts WHERE normalized_name = ?
  `).bind(accountName.normalizedName).first();

  const salt = account ? hexToBytes(account.passwordSalt) : new Uint8Array(16);
  const expectedHash = account ? hexToBytes(account.passwordHash) : new Uint8Array(32);
  const actualHash = await derivePasswordHash(parsed.value.password, salt);
  if (!account || expectedHash.length !== actualHash.length || !hashesMatch(expectedHash, actualHash)) {
    return error("Display name or password was not accepted.", 401);
  }

  const session = await createChatSession(env, account.id);
  return respond({
    token: session.token,
    expiresAt: session.expiresAt,
    account: { displayName: account.displayName, isDeveloper: false }
  });
}

async function getChatAccount(request, env) {
  const session = await authenticateChatSession(request, env.DB);
  if (!session) return error("Sign in to continue.", 401);
  return respond({
    account: { displayName: session.displayName, isDeveloper: session.isDeveloper }
  });
}

async function logoutChatAccount(request, env) {
  const session = await authenticateChatSession(request, env.DB);
  if (!session) return error("Sign in to continue.", 401);
  await env.DB.prepare("DELETE FROM chat_sessions WHERE token_hash = ?")
    .bind(session.tokenHash).run();
  return respond({ loggedOut: true });
}

async function promoteChatSession(request, env) {
  const session = await authenticateChatSession(request, env.DB);
  if (!session) return error("Sign in to use the developer code.", 401);
  const expectedCode = env.DEVELOPER_UNLOCK_CODE;
  if (typeof expectedCode !== "string" || expectedCode.length < 12 || expectedCode.length > 256) {
    return error("Developer access is not configured.", 503);
  }
  const limited = await checkChatRateLimit(
    env,
    `chat-developer:${getClientIp(request)}`,
    "Too many developer code attempts. Please wait a minute and try again."
  );
  if (limited) return limited;

  const parsed = await readJsonBody(request, 1024);
  if (parsed.response) return parsed.response;
  if (typeof parsed.value.code !== "string" || parsed.value.code.length < 1
    || parsed.value.code.length > 256) {
    return error("A valid developer code is required.", 400);
  }
  const encoder = new TextEncoder();
  const [expectedDigest, suppliedDigest] = await Promise.all([
    sha256(encoder.encode(expectedCode)),
    sha256(encoder.encode(parsed.value.code))
  ]);
  if (!hashesMatch(expectedDigest, suppliedDigest)) {
    return error("The developer code was not accepted.", 401);
  }

  await env.DB.prepare("UPDATE chat_sessions SET is_developer = 1 WHERE token_hash = ?")
    .bind(session.tokenHash).run();
  return respond({
    account: { displayName: session.displayName, isDeveloper: true }
  });
}

async function getChatMessages(request, env) {
  const session = await authenticateChatSession(request, env.DB);
  const afterParam = new URL(request.url).searchParams.get("after");
  const afterId = afterParam === null ? null : Number(afterParam);
  if (afterParam !== null && (!Number.isSafeInteger(afterId) || afterId < 0)) {
    return error("Message cursor must be a non-negative whole number.", 400);
  }

  const result = afterId === null
    ? await env.DB.prepare(`
      SELECT id, display_name AS displayName, is_developer AS isDeveloper,
        account_id AS accountId, body, created_at AS createdAt
      FROM chat_messages ORDER BY id DESC LIMIT ?
    `).bind(chatMessageLimit).all()
    : await env.DB.prepare(`
      SELECT id, display_name AS displayName, is_developer AS isDeveloper,
        account_id AS accountId, body, created_at AS createdAt
      FROM chat_messages WHERE id > ? ORDER BY id ASC LIMIT ?
    `).bind(afterId, chatMessageLimit).all();
  const messages = result.results ?? [];
  if (afterId === null) messages.reverse();
  return respond({
    messages: messages.map((message) => ({
      id: message.id,
      displayName: message.isDeveloper === 1 ? "Developer" : message.displayName,
      isDeveloper: message.isDeveloper === 1,
      isOwn: session?.accountId === message.accountId,
      body: message.body,
      createdAt: message.createdAt
    }))
  });
}

async function postChatMessage(request, env) {
  const session = await authenticateChatSession(request, env.DB);
  if (!session) return error("Sign in to post a message.", 401);
  const limited = await checkChatRateLimit(
    env,
    `chat-post:${session.accountId}`,
    "You are sending messages too quickly. Please wait a minute and try again."
  );
  if (limited) return limited;

  const parsed = await readJsonBody(request, 4096);
  if (parsed.response) return parsed.response;
  if (typeof parsed.value.body !== "string") return error("Message must be text.", 400);
  const body = parsed.value.body.trim();
  if ([...body].length < 1 || [...body].length > chatMessageMaxLength
    || /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/u.test(body)) {
    return error(`Message must be 1–${chatMessageMaxLength} characters and cannot contain control characters.`, 400);
  }

  const createdAt = new Date().toISOString();
  const displayName = session.isDeveloper ? "Developer" : session.displayName;
  const result = await env.DB.prepare(`
    INSERT INTO chat_messages (account_id, display_name, is_developer, body, created_at)
    VALUES (?, ?, ?, ?, ?)
  `).bind(session.accountId, displayName, session.isDeveloper ? 1 : 0, body, createdAt).run();
  return respond({
    message: {
      id: result.meta?.last_row_id,
      displayName,
      isDeveloper: session.isDeveloper,
      body,
      createdAt
    }
  }, 201);
}

async function deleteChatMessage(request, env, messageId) {
  const session = await authenticateChatSession(request, env.DB);
  if (!session) return error("Sign in to continue.", 401);
  const result = session.isDeveloper
    ? await env.DB.prepare("DELETE FROM chat_messages WHERE id = ?").bind(messageId).run()
    : await env.DB.prepare("DELETE FROM chat_messages WHERE id = ? AND account_id = ?")
      .bind(messageId, session.accountId).run();
  if (result.meta?.changes === 0) return error("Message was not found.", 404);
  return respond({ deleted: true });
}

async function deleteChatAccount(request, env) {
  const session = await authenticateChatSession(request, env.DB);
  if (!session) return error("Sign in to continue.", 401);
  const limited = await checkChatRateLimit(
    env,
    `chat-delete-account:${session.accountId}`,
    "Too many account deletion attempts. Please wait a minute and try again."
  );
  if (limited) return limited;
  const parsed = await readJsonBody(request, 1024);
  if (parsed.response) return parsed.response;
  if (!isValidChatPassword(parsed.value.password)) {
    return error("Password was not accepted.", 401);
  }

  const account = await env.DB.prepare(`
    SELECT password_salt AS passwordSalt, password_hash AS passwordHash
    FROM chat_accounts WHERE id = ?
  `).bind(session.accountId).first();
  if (!account) return error("Account was not found.", 404);
  const actualHash = await derivePasswordHash(parsed.value.password, hexToBytes(account.passwordSalt));
  const expectedHash = hexToBytes(account.passwordHash);
  if (!hashesMatch(actualHash, expectedHash)) return error("Password was not accepted.", 401);

  await env.DB.prepare("DELETE FROM chat_accounts WHERE id = ?").bind(session.accountId).run();
  return respond({ deleted: true });
}

async function verifyDeveloperUnlock(request, env) {
  const expectedCode = env.DEVELOPER_UNLOCK_CODE;
  if (typeof expectedCode !== "string" || expectedCode.length < 12 || expectedCode.length > 256) {
    return error("Developer unlock is not configured.", 503);
  }

  const clientIp = getClientIp(request);
  const { success } = await env.SUBMISSION_LIMITER.limit({ key: `developer-unlock:${clientIp}` });
  if (!success) return error("Too many code attempts. Please wait a minute and try again.", 429);

  let body;
  try {
    body = await readLimitedBody(request, 1024);
  } catch {
    return error("Request body must be valid UTF-8.", 400);
  }
  if (body === null) return error("Request body is too large.", 413);

  let value;
  try {
    value = JSON.parse(body);
  } catch {
    return error("Request body must be valid JSON.", 400);
  }
  if (!value || typeof value !== "object" || Array.isArray(value)
    || typeof value.code !== "string" || value.code.length < 1 || value.code.length > 256) {
    return error("A valid developer code is required.", 400);
  }

  const encoder = new TextEncoder();
  const [expectedDigest, suppliedDigest] = await Promise.all([
    crypto.subtle.digest("SHA-256", encoder.encode(expectedCode)),
    crypto.subtle.digest("SHA-256", encoder.encode(value.code))
  ]);
  if (!hashesMatch(new Uint8Array(expectedDigest), new Uint8Array(suppliedDigest))) {
    return error("The developer code was not accepted.", 401);
  }

  return respond({ unlocked: true });
}

async function getLeaderboard(request, db) {
  const url = new URL(request.url);
  const sort = url.searchParams.get("sort") === "newest" ? "newest" : "performance";
  const benchmarkType = url.searchParams.get("type") ?? "cpu";
  if (!benchmarkTypes.has(benchmarkType)) {
    return error("Benchmark type must be cpu or gpu.", 400);
  }
  const requestedLimit = Number(url.searchParams.get("limit") ?? maxEntries);
  const limit = Number.isSafeInteger(requestedLimit)
    ? Math.max(1, Math.min(requestedLimit, maxEntries))
    : maxEntries;
  const orderBy = sort === "newest"
    ? "submitted_at DESC, hashes_per_second DESC, id ASC"
    : "hashes_per_second DESC, submitted_at ASC, id ASC";
  const statement = db.prepare(`
    SELECT id, cpu_model AS cpuModel, architecture, source,
      benchmark_type AS benchmarkType, backend, hashes,
      elapsed_seconds AS elapsedSeconds, thread_count AS threadCount,
      hashes_per_second AS hashesPerSecond, submitted_at AS submittedAt,
      verification_status AS verificationStatus,
      ROW_NUMBER() OVER (
        PARTITION BY benchmark_type, backend, architecture
        ORDER BY hashes_per_second DESC, submitted_at ASC, id ASC
      ) AS categoryRank
    FROM leaderboard_entries
    WHERE benchmark_type = ?
    ORDER BY ${orderBy}
    LIMIT ?
  `).bind(benchmarkType, limit);
  const result = await statement.all();
  return respond({ entries: result.results ?? [] });
}

async function submit(request, env) {
  const clientIp = request.headers.get("CF-Connecting-IP") ?? "unknown";
  const { success } = await env.SUBMISSION_LIMITER.limit({ key: clientIp });
  if (!success) return error("Too many submissions. Please wait a minute and try again.", 429);

  let body;
  try {
    body = await readLimitedBody(request, 4096);
  } catch {
    return error("Request body must be valid UTF-8.", 400);
  }
  if (body === null) return error("Submission is too large.", 413);

  let value;
  try {
    value = JSON.parse(body);
  } catch {
    return error("Request body must be valid JSON.", 400);
  }

  const normalized = normalizeSubmission(value);
  if (normalized.error) return error(normalized.error, 400);

  const entry = normalized.submission;
  const id = crypto.randomUUID();
  const submittedAt = new Date().toISOString();
  await env.DB.prepare(`
    INSERT INTO leaderboard_entries (
      id, cpu_model, architecture, source, benchmark_type, backend, hashes,
      elapsed_seconds, thread_count, hashes_per_second, submitted_at, verification_status
    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'unverified')
  `).bind(
    id,
    entry.cpuModel,
    entry.architecture,
    entry.source,
    entry.benchmarkType,
    entry.backend,
    entry.hashes,
    entry.elapsedSeconds,
    entry.threadCount,
    entry.hashesPerSecond,
    submittedAt
  ).run();

  return respond({ id, submittedAt, verificationStatus: "unverified" }, 201);
}

const chatEndpoints = new Set([
  "/api/chat/register",
  "/api/chat/login",
  "/api/chat/logout",
  "/api/chat/me",
  "/api/chat/account",
  "/api/chat/developer-role",
  "/api/chat/messages"
]);

async function handleChatRequest(request, env, pathname) {
  try {
    if (pathname === "/api/chat/register" && request.method === "POST") {
      return await registerChatAccount(request, env);
    }
    if (pathname === "/api/chat/login" && request.method === "POST") {
      return await loginChatAccount(request, env);
    }
    if (pathname === "/api/chat/logout" && request.method === "POST") {
      return await logoutChatAccount(request, env);
    }
    if (pathname === "/api/chat/account" && request.method === "DELETE") {
      return await deleteChatAccount(request, env);
    }
    if (pathname === "/api/chat/me" && request.method === "GET") {
      return await getChatAccount(request, env);
    }
    if (pathname === "/api/chat/developer-role" && request.method === "POST") {
      return await promoteChatSession(request, env);
    }
    if (pathname === "/api/chat/messages" && request.method === "GET") {
      return await getChatMessages(request, env);
    }
    if (pathname === "/api/chat/messages" && request.method === "POST") {
      return await postChatMessage(request, env);
    }
    const messageMatch = pathname.match(/^\/api\/chat\/messages\/([1-9]\d*)$/u);
    if (messageMatch && request.method === "DELETE") {
      const messageId = Number(messageMatch[1]);
      if (!Number.isSafeInteger(messageId)) return error("Message id is invalid.", 400);
      return await deleteChatMessage(request, env, messageId);
    }
    return error("Method not allowed.", 405);
  } catch (cause) {
    console.error("Chat request failed.", cause);
    return error("Chat is temporarily unavailable. Please try again later.", 503);
  }
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (!url.pathname.startsWith("/api/")) {
      return env.ASSETS.fetch(request);
    }

    if (request.method === "OPTIONS"
      && (url.pathname === "/api/leaderboard"
        || url.pathname === "/api/submissions"
        || url.pathname === "/api/developer-unlock"
        || chatEndpoints.has(url.pathname)
        || /^\/api\/chat\/messages\/[1-9]\d*$/u.test(url.pathname))) {
      return new Response(null, { status: 204, headers: corsHeaders });
    }

    if (chatEndpoints.has(url.pathname)
      || /^\/api\/chat\/messages\/[1-9]\d*$/u.test(url.pathname)) {
      return await handleChatRequest(request, env, url.pathname);
    }

    if (url.pathname === "/api/leaderboard" && request.method === "GET") {
      try {
        return await getLeaderboard(request, env.DB);
      } catch (cause) {
        console.error("Could not read the public leaderboard.", cause);
        return error("The leaderboard is temporarily unavailable.", 503);
      }
    }

    if (url.pathname === "/api/submissions" && request.method === "POST") {
      try {
        return await submit(request, env);
      } catch (cause) {
        console.error("Could not save a public leaderboard submission.", cause);
        return error("The submission could not be saved. Please try again later.", 503);
      }
    }

    if (url.pathname === "/api/developer-unlock" && request.method === "POST") {
      try {
        return await verifyDeveloperUnlock(request, env);
      } catch (cause) {
        console.error("Could not validate a developer code.", cause);
        return error("Developer code validation is temporarily unavailable.", 503);
      }
    }

    if (url.pathname.startsWith("/api/")) {
      return error("API endpoint not found.", 404);
    }

    return error("Method not allowed.", 405);
  }
};
