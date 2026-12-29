// J-Quants API から、1社分の過去の株価を取る。
// 規約により、データは本人だけが使う。ここには保存も記録もしない。
const BASE = "https://api.jquants.com/v2/equities";
const TIMEOUT_MS = 15_000;
const MAX_PAGES = 3; // 無料プランは1分に5回までのため、何度も呼ばない

/** 期間は指定しない（使っているプランの範囲に自動で合わせてくれるため）。 */
export async function getPrices(code, key, fetcher) {
    // 例：1234、186A
    if (!/^\d[0-9A-Z]\d[0-9A-Z]$/.test(code)) {
        return { status: 400, error: "bad_request" };
    }

    const bars = [];
    let page = "";
    for (let i = 0; i < MAX_PAGES; i++) {
        const query = new URLSearchParams(page ? { code, pagination_key: page } : { code });
        const { body, failure } = await get(`${BASE}/bars/daily?${query}`, key, fetcher);
        if (failure) {
            return failure;
        }

        bars.push(...(body.data ?? []));
        page = body.pagination_key ?? "";
        if (!page) {
            break;
        }
    }

    // 値がない日は、売買が成立しなかった日。株式分割などを調整した値を使う
    const days = bars.filter((b) => b.AdjO != null && b.AdjH != null && b.AdjL != null && b.AdjC != null)
        .sort((a, b) => a.Date < b.Date ? -1 : 1);
    if (days.length === 0) {
        return { status: 404, error: "no_data" };
    }

    const company = await get(`${BASE}/master?${new URLSearchParams({ code })}`, key, fetcher);
    const yen = (field) => days.map((b) => Math.max(1, Math.round(b[field])));
    return {
        name: company.body?.data?.at(-1)?.CoName ?? "",
        days: days.map((b) => b.Date),
        open: yen("AdjO"), high: yen("AdjH"), low: yen("AdjL"), close: yen("AdjC"),
        volume: days.map((b) => Math.round((b.AdjVo ?? 0) / 100)), // 百株
    };
}

async function get(url, key, fetcher) {
    try {
        const response = await fetcher(url, { headers: { "x-api-key": key }, signal: AbortSignal.timeout(TIMEOUT_MS) });
        if (response.ok) {
            return { body: await response.json() };
        }

        console.warn(`J-Quants: ${response.status}`);
        return {
            failure: response.status === 429 ? { status: 429, error: "too_many_requests" }
                : response.status === 403 ? { status: 502, error: "bad_api_key" }
                : { status: 502, error: "upstream_error" },
        };
    } catch {
        return { failure: { status: 502, error: "upstream_error" } };
    }
}

/**
 * J-Quants API の上場銘柄一覧を、そのまま本人のブラウザに渡す（おまかせで選ぶ会社に使う）。
 * 一覧は大きいため、ここでは読み解かずに流すだけにする（無料プランの CPU 時間の上限が 10 ミリ秒のため）。
 * 絞り込みと保存は、本人のブラウザで行う。
 */
export async function getCompanyList(page, key, fetcher) {
    if (page.length > 1_000 || !/^[\w\-+/=.]*$/.test(page)) {
        return { status: 400, error: "bad_request" };
    }

    const first = await open(`${BASE}/master?${new URLSearchParams(page ? { pagination_key: page } : {})}`, key, fetcher);
    if (first.response || page || first.status !== 400) {
        return first;
    }

    // 日付を指定しないと断られるプランのときは、無料プランで取れる範囲（12週間より前）の日付で取り直す
    const date = new Date(Date.now() - 13 * 7 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);
    return open(`${BASE}/master?${new URLSearchParams({ date })}`, key, fetcher);
}

async function open(url, key, fetcher) {
    try {
        const response = await fetcher(url, { headers: { "x-api-key": key }, signal: AbortSignal.timeout(TIMEOUT_MS) });
        if (response.ok) {
            return { response };
        }

        console.warn(`J-Quants: ${response.status}`);
        return response.status === 429 ? { status: 429, error: "too_many_requests" }
            : response.status === 403 ? { status: 502, error: "bad_api_key" }
            : { status: response.status === 400 ? 400 : 502, error: response.status === 400 ? "bad_request" : "upstream_error" };
    } catch {
        return { status: 502, error: "upstream_error" };
    }
}
