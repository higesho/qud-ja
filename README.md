# ケイブス・オブ・クアド 日本語化パッチ

「Caves of Qud」の Steam 版を日本語で遊べるようにする、非公式のファンメイド日本語化パッチです。
開発元・販売元とは関係ありません。

- サイト（紹介・入れ方）: https://higesho.github.io/qud-ja/
- ダウンロード: [リリース](https://github.com/higesho/qud-ja/releases)

ゲームのフォルダに `version.dll` と `CavesOfQud_JP` フォルダを置くだけで日本語になり、消せば英語に戻ります。
ゲームのファイルは書き換えません。配布物には原作のプログラムやデータは入っていません。

## ソース

`src/` は日本語化 DLL（`version.dll`）のソースです。C の部分と、DLL に埋め込む C# の部分（`managed/`）があります。
`build.bat` は Visual Studio 2022 とゲームの `CoQ_Data\Managed` を使ってビルドします。フックには MinHook（`minhook/`、BSD ライセンス）を使っています。

## ご意見・誤訳の報告

誤訳や不自然な訳に気づいたら、Issues で教えてください。

## クレジット・権利

- パッチのプログラムは MIT ライセンスです（LICENSE）。
- Caves of Qud の権利は Freehold Games にあります。ゲームの画像・文章の権利は原作の権利者にあります。
