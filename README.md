# かぶレン

株式投資の基礎を、架空の市場で練習しながら学ぶための Web アプリです（開発中）。

> **ご注意**：学習用のアプリです。登場する会社・ニュース・株価はすべて架空で、実在の企業や将来の値動きとは関係ありません。投資を勧めるものではありません。

- 公開ページ：https://fumi0220.github.io/kaburen/
- 使っている技術：C# / .NET 10 / Blazor WebAssembly / xUnit

## 手元で動かす

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) が必要です。ターミナルで `kaburen` フォルダに移動してから実行します。

```bash
dotnet run --project src/Kaburen.Web
```

`Now listening on: http://localhost:5147` と表示されたら、その URL をブラウザで開きます。
終了するときは、ターミナルで `control` + `C` を押します。

## テストする

```bash
dotnet test Kaburen.sln
```

## 公開する

`main` ブランチに Push すると、GitHub Actions がテストとビルドを行い、GitHub Pages に公開します。テストに失敗したときは公開されません。
設定は `.github/workflows/deploy.yml` にあります。

## フォルダ構成

| 場所 | 内容 |
|---|---|
| `src/Kaburen.Core.Common` | 商品に共通の計算処理 |
| `src/Kaburen.Core.Stocks` | 株式版の計算処理 |
| `src/Kaburen.Web` | 画面 |
| `worker` | AIコーチの中継サーバー（Cloudflare Workers） |
| `tests` | 単体テスト |
