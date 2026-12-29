import assert from "node:assert/strict";
import { test } from "node:test";
import { handle } from "../src/coach.js";

const ORIGIN = "https://fumi0220.github.io";
const CODE = "test-code-0123456789";
const env = { ALLOWED_ORIGINS: ORIGIN, GEMINI_MODELS: "main,sub", DAILY_LIMIT: "30", NEWS_MODELS: "news", NEWS_DAILY_LIMIT: "100", GEMINI_API_KEY: "dummy", JQUANTS_API_KEY: "jq", ACCESS_CODE: CODE };

const answer = (text, finishReason = "STOP") => () => Response.json({ candidates: [{ finishReason, content: { parts: [{ text }] } }] });
const status = (code) => () => new Response("", { status: code });

/** 偽の Gemini（1つ目、2つ目のモデルの順）を使って呼び出す。 */
async function call({ body = { text: "質問" }, headers = {}, method = "POST", path = "/api/coach", gemini = [answer("コメント")], remaining = 29, settings = {} } = {}) {
    const sent = [];
    const counters = [];
    let counted = 0;
    const response = await handle(
        new Request(`https://worker.example${path}`, {
            method, headers: { Origin: ORIGIN, "X-Access-Code": CODE, ...headers },
            body: method === "POST" ? (typeof body === "string" ? body : JSON.stringify(body)) : undefined,
        }),
        { ...env, ...settings },
        {
            fetch: async (url, init) => { sent.push({ url, init }); return gemini[sent.length - 1](); },
            countUp: async (day, limit, name) => { counted++; counters.push([limit, name]); return remaining; },
        });
    return { status: response.status, headers: response.headers, body: method === "OPTIONS" ? null : await response.json(), sent, counted, counters };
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

const bar = (Date, price, volume = 12_300) => ({ Date, Code: "12340", O: 1, H: 1, L: 1, C: 1, AdjO: price, AdjH: price + 5.4, AdjL: price - 5, AdjC: price + 0.6, AdjVo: volume });
const prices = (gemini, options = {}) => call({ method: "GET", path: "/api/prices?code=1234", gemini, ...options });
const name = () => Response.json({ data: [{ CoName: "テスト社" }] });

test("株価を、調整済みの値で日付の順に返す", async () => {
    const r = await prices([() => Response.json({ data: [bar("2026-01-06", 101), { ...bar("2026-01-07", 1), AdjO: null }, bar("2026-01-05", 100)] }), name]);
    assert.deepEqual(r.body, {
        ok: true, name: "テスト社", days: ["2026-01-05", "2026-01-06"],
        open: [100, 101], high: [105, 106], low: [95, 96], close: [101, 102], volume: [123, 123],
    });
    assert.equal(r.sent[0].url, "https://api.jquants.com/v2/equities/bars/daily?code=1234");
    assert.equal(r.sent[0].init.headers["x-api-key"], "jq");
    assert.equal(r.counted, 0);
});

test("続きがあれば、続きも取る", async () => {
    const r = await prices([() => Response.json({ data: [bar("2026-01-05", 100)], pagination_key: "a b" }), () => Response.json({ data: [bar("2026-01-06", 101)] }), name]);
    assert.equal(r.body.days.length, 2);
    assert.ok(r.sent[1].url.endsWith("&pagination_key=a+b"));
});

test("会社名が取れなくても、株価は返す", async () => {
    assert.equal((await prices([() => Response.json({ data: [bar("2026-01-05", 100)] }), status(429)])).body.name, "");
});

test("株価が取れないときは、理由を返す", async () => {
    assert.equal((await prices([status(429)])).body.error, "too_many_requests");
    assert.equal((await prices([status(403)])).body.error, "bad_api_key");
    assert.equal((await prices([status(500)])).body.error, "upstream_error");
    assert.equal((await prices([() => { throw new Error("通信エラー"); }])).body.error, "upstream_error");
    assert.equal((await prices([() => Response.json({ data: [] })])).body.error, "no_data");
});

test("株価も、合言葉とキーがなければ使えず、おかしな番号は断る", async () => {
    assert.equal((await prices([], { headers: { "X-Access-Code": "wrong" } })).body.error, "wrong_code");
    assert.equal((await prices([], { settings: { JQUANTS_API_KEY: undefined } })).body.error, "not_configured");
    for (const code of ["", "12", "12345", "abcd", "1234%26date=1"]) {
        const r = await prices([], { path: `/api/prices?code=${code}` });
        assert.deepEqual([r.body.error, r.sent.length], ["bad_request", 0]);
    }
});

const news = (...gemini) => call({ path: "/api/news", gemini });

test("ニュースは、別の回数とモデルを使い、一覧で返す", async () => {
    const r = await news(answer('[{"id":3,"title":"見出し","body":"本文","extra":1}]'));
    assert.deepEqual(r.body, { ok: true, items: [{ id: 3, title: "見出し", body: "本文" }], remaining: 29 });
    assert.deepEqual(r.counters, [[100, "news"]]);
    assert.ok(r.sent[0].url.includes("/models/news:"));
    assert.equal(JSON.parse(r.sent[0].init.body).generationConfig.responseMimeType, "application/json");
    assert.deepEqual((await call()).counters, [[30, "total"]]);
});

test("ニュースの形がおかしければ、エラーを返す", async () => {
    for (const text of ["文章", '{"id":1}', "[null]"]) {
        assert.equal((await news(answer(text))).body.error, "upstream_error");
    }
});

const companies = (gemini, options = {}) => call({ method: "GET", path: "/api/companies", gemini, ...options });

test("銘柄一覧は、J-Quants の答えをそのまま渡す", async () => {
    const r = await companies([() => Response.json({ data: [{ Code: "72030", CoName: "テスト", ScaleCat: "TOPIX Core30" }] })]);
    assert.equal(r.status, 200);
    assert.equal(r.body.data[0].Code, "72030");
    assert.equal(r.headers.get("Access-Control-Allow-Origin"), ORIGIN);
    assert.equal(r.sent[0].init.headers["x-api-key"], "jq");
    assert.ok(r.sent[0].url.endsWith("/equities/master?"));
    assert.equal(r.counted, 0);
});

test("銘柄一覧の続きを取り、日付が要るプランなら日付を付けて取り直す", async () => {
    const next = await companies([() => Response.json({ data: [] })], { path: "/api/companies?page=abc%2B1" });
    assert.ok(next.sent[0].url.includes("pagination_key=abc%2B1"));

    const retry = await companies([status(400), () => Response.json({ data: [] })]);
    assert.equal(retry.status, 200);
    assert.match(retry.sent[1].url, /date=\d{4}-\d{2}-\d{2}$/);
});

test("銘柄一覧が取れないときは、理由を返す", async () => {
    assert.equal((await companies([status(429)])).body.error, "too_many_requests");
    assert.equal((await companies([status(403)])).body.error, "bad_api_key");
    assert.equal((await companies([status(500)])).body.error, "upstream_error");
    assert.equal((await companies([], { path: "/api/companies?page=a%20b" })).body.error, "bad_request");
    assert.equal((await companies([], { headers: { "X-Access-Code": "wrong" } })).body.error, "wrong_code");
});
