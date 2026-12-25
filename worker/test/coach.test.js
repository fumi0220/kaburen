import assert from "node:assert/strict";
import { test } from "node:test";
import { handle } from "../src/coach.js";

const ORIGIN = "https://fumi0220.github.io";
const CODE = "test-code-0123456789";
const env = { ALLOWED_ORIGINS: ORIGIN, GEMINI_MODELS: "main,sub", DAILY_LIMIT: "30", GEMINI_API_KEY: "dummy", ACCESS_CODE: CODE };

const answer = (text, finishReason = "STOP") => () => Response.json({ candidates: [{ finishReason, content: { parts: [{ text }] } }] });
const status = (code) => () => new Response("", { status: code });

/** 偽の Gemini（1つ目、2つ目のモデルの順）を使って呼び出す。 */
async function call({ body = { text: "質問" }, headers = {}, method = "POST", path = "/api/coach", gemini = [answer("コメント")], remaining = 29, settings = {} } = {}) {
    const sent = [];
    let counted = 0;
    const response = await handle(
        new Request(`https://worker.example${path}`, {
            method, headers: { Origin: ORIGIN, "X-Access-Code": CODE, ...headers },
            body: method === "POST" ? (typeof body === "string" ? body : JSON.stringify(body)) : undefined,
        }),
        { ...env, ...settings },
        {
            fetch: async (url, init) => { sent.push({ url, init }); return gemini[sent.length - 1](); },
            countUp: async () => { counted++; return remaining; },
        });
    return { status: response.status, headers: response.headers, body: method === "OPTIONS" ? null : await response.json(), sent, counted };
}

test("コメントと残りの回数を返し、キーはURLに入れない", async () => {
    const r = await call();
    assert.deepEqual(r.body, { ok: true, comment: "コメント", remaining: 29 });
    assert.equal(r.headers.get("Access-Control-Allow-Origin"), ORIGIN);
    assert.equal(r.sent[0].init.headers["x-goog-api-key"], "dummy");
    assert.ok(!r.sent[0].url.includes("dummy"));
});

test("ほかのサイトからは使えない", async () => {
    const r = await call({ headers: { Origin: "https://example.com" } });
    assert.equal(r.status, 403);
    assert.equal(r.headers.get("Access-Control-Allow-Origin"), null);
    assert.equal(r.sent.length, 0);
});

test("合言葉が違うと使えず、回数も減らない", async () => {
    for (const code of ["", "wrong", CODE + "x"]) {
        const r = await call({ headers: { "X-Access-Code": code } });
        assert.deepEqual([r.status, r.body.error, r.counted, r.sent.length], [401, "wrong_code", 0, 0]);
    }
});

test("キーや合言葉の設定がまだなら、そのことを返す", async () => {
    for (const settings of [{ GEMINI_API_KEY: undefined }, { ACCESS_CODE: undefined }, { ACCESS_CODE: "short" }]) {
        assert.equal((await call({ settings })).body.error, "not_configured");
    }
});

test("形式や大きさがおかしい文章は断り、回数も減らない", async () => {
    for (const body of ["", "{", "null", { text: "" }, { text: 1 }, { text: "あ".repeat(4_001) }, "x".repeat(20_000)]) {
        const r = await call({ body });
        assert.deepEqual([r.status, r.body.error, r.counted], [400, "bad_request", 0]);
    }
});

test("1日の上限に達したら、Gemini を呼ばない", async () => {
    const r = await call({ remaining: -1 });
    assert.deepEqual([r.status, r.body.error, r.sent.length], [429, "rate_limited", 0]);
});

test("1つ目のモデルが使えなければ、2つ目を使う", async () => {
    for (const first of [status(429), status(503), answer("途中", "MAX_TOKENS"), answer("", "SAFETY"), () => { throw new Error("通信エラー"); }]) {
        const r = await call({ gemini: [first, answer("2つ目")] });
        assert.equal(r.body.comment, "2つ目");
    }
});

test("どちらのモデルも使えなければ、理由を返す", async () => {
    assert.equal((await call({ gemini: [status(429), status(429)] })).body.error, "quota_exceeded");
    assert.equal((await call({ gemini: [status(500), status(403)] })).body.error, "upstream_error");
});

test("事前の確認（OPTIONS）と、ほかのURLへの対応", async () => {
    assert.equal((await call({ method: "OPTIONS" })).status, 204);
    assert.equal((await call({ method: "GET" })).status, 404);
    assert.equal((await call({ path: "/" })).status, 404);
});
