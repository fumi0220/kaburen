// 中継サーバー。
// APIキーをブラウザに渡さずに、かぶレンから Gemini API と J-Quants API（どちらも無料枠）を使うためのもの。
// 受け取った文章と答えは、ここには保存も記録もしない。
import { DurableObject } from "cloudflare:workers";
import { handle } from "./coach.js";

export default {
    fetch: (request, env) => handle(request, env, {
        fetch: (url, init) => fetch(url, init),
        countUp: (day, limit, name) => env.COUNTER.get(env.COUNTER.idFromName(name)).countUp(day, limit),
    }),
};

// 1日の利用回数を数える。同時に呼ばれても、上限を超えない。
export class DailyCounter extends DurableObject {
    // 使えるときは残りの回数、上限に達しているときは -1 を返す
    async countUp(day, limit) {
        const saved = await this.ctx.storage.get("count");
        const used = saved?.day === day ? saved.used : 0;
        if (used >= limit) {
            return -1;
        }

        await this.ctx.storage.put("count", { day, used: used + 1 });
        return limit - used - 1;
    }
}
