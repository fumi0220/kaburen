// C# から呼び出す、ブラウザの機能を使うための小さな関数。
// 計算や判断は C# 側で行い、ここには書かない。

// ----- 保存（localStorage） -----
export const getItem = (key) => localStorage.getItem(key);
export const setItem = (key, value) => localStorage.setItem(key, value);
export const removeItem = (key) => localStorage.removeItem(key);
export const getKeys = () => Object.keys(localStorage);

// ----- 表示テーマ（dark / light / system） -----
export function applyTheme(theme) {
    document.documentElement.dataset.theme = theme;
}

// ----- 画面の切り替え：いちばん上に戻す -----
export const scrollToTop = () => window.scrollTo(0, 0);

// ----- チャート：触れた場所が、左端から何割の位置か（0〜1）を返す -----
export function relativeX(element, clientX) {
    const box = element.getBoundingClientRect();
    return Math.min(1, Math.max(0, (clientX - box.left) / box.width));
}

// ----- ファイルの書き出し -----
// スマホでは共有の画面（「ファイルに保存」など）、PCではダウンロードにする。
// 戻り値：shared（共有した） / cancelled（取りやめた） / downloaded（ダウンロードした）
export async function saveFile(name, text) {
    const file = new File([text], name, { type: "application/json" });
    const isTouch = matchMedia("(pointer: coarse)").matches;

    if (isTouch && navigator.canShare?.({ files: [file] })) {
        try {
            await navigator.share({ files: [file] });
            return "shared";
        } catch (error) {
            if (error.name === "AbortError") {
                return "cancelled";
            }
            // 共有できなかったときは、下のダウンロードを試す
        }
    }

    const url = URL.createObjectURL(file);
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 10_000);
    return "downloaded";
}

// ----- 文字をコピーする。できなかったときは false を返す -----
export async function copyText(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        return false;
    }
}
