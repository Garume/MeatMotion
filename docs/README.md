# ドキュメントをビルドする

`pages/` のMarkdownを編集し、ソースツリーのルートで次を実行します。Python 3.10以降と.NET 8 SDK以降（.NET 8ランタイムを含む）を使用します。初回はNuGetからRoslynを復元します。

```sh
python -m pip install -r docs/requirements.txt
python docs/build.py
python docs/check.py
python -m http.server 4173 --bind 127.0.0.1 --directory docs/_site
```

プレビューは [localhost:4173](http://localhost:4173/) です。出力先の `_site/` を静的ホストの公開ディレクトリに指定します。ビルドには `docs/examples/sequence-preview.csv` が必要です。ベンチマークの表は日英のMarkdownにあります。トップページは `home/ja.html` と `home/en.html`、共通の枠は `layout.html`、見た目は `assets/site.css` と `assets/site.js` です。トップページの棒グラフの数値は手で書いているので、ベンチマークを測り直したら合わせて更新します。デモには101時点のサンプルを使い、Unity用tarballはビルド時に生成します。

カスタムドメインは `meatmotion.garume.work` です。ホスト側でこのドメインを登録して表示されたDNSレコードを設定し、HTTPSが有効になったら `/start/` のダウンロードとOGPを確認します。ビルドはcanonical・sitemap・OGP・CNAMEを同じドメインにそろえます。

## API reference

ビルド後は[日本語API索引](http://localhost:4173/api/)か[英語API索引](http://localhost:4173/en/api/)を開きます。たとえば [MotionHandle.Time](http://localhost:4173/api/motionhandle/#member-time) でシークの仕様を読み、各宣言のファイル名から実装の該当行に移れます。メンバー単位・オーバーロード単位の固定リンク、引数、戻り値、ビルド条件を掲載しています。ページ末尾のMarkdownリンクから同じ内容のテキスト版を取得できます。

The [English API reference](http://localhost:4173/en/api/) is generated from the package's C# source. With Python 3.10+ and the .NET 8 SDK and runtime installed, run the commands above to build and preview it. Search by a type, member or qualified name such as `MotionHandle.TryCancel()`. Each overload links to its implementation and has a permanent fragment.

公開用に空のディレクトリへ生成する場合は `python docs/build.py --output dist`、検証には `python docs/check.py --site dist` を使います。

公開型はパッケージのC#宣言をRoslynで抽出します。partial型を統合し、内部型の公開メンバーは除外します。索引の対象はパッケージが明示的に宣言したAPIです。コンパイラー合成メンバー、基底・外部ライブラリから継承したメンバーは件数に含めません。型の説明とメンバーの仕様は `reference/*.tsv`、実行例は `reference/examples/*.md` で編集します。サンプルのC#は日本語版・英語版・Play Modeテストで共有します。

```sh
python docs/tools/check_examples.py --unity "/path/to/Unity"
```

このコマンドは一時プロジェクトに生成済みのtarballを入れ、掲載コードをUnity Test Runnerで実行します。出力したプロジェクトとXMLレポートの場所は実行時に表示します。

## 検索と引用

導入・移行・ベンチマーク・FAQ・API本文は静的HTMLに含めています。各言語で個別のcanonicalを指定し、相互のhreflangで翻訳をつなぎます。サイトマップは本文のページを列挙し、行番号付きソースビューにはnoindexを指定します。FAQの答えには実測データまたはAPIの該当箇所へのリンクがあります。[Googleの多言語ページの仕様](https://developers.google.com/search/docs/specialty/international/localized-versions)

`/llms.txt` は文書を選ぶための索引です。型ごとのMarkdownを直接取得できます。GoogleのAI検索も通常の検索と同様にクロール・インデックス登録可能な本文を必要とし、専用のファイルや特別な構造化データを求めていません。OpenAIの検索クローラーはOAI-SearchBotです。静的サイトのrobots.txtは本文の取得を許可しています。[Google Search Central](https://developers.google.com/search/docs/appearance/ai-features) · [OpenAIのクローラー](https://developers.openai.com/api/docs/bots)

公開後はSearch Consoleでサイトマップを送信し、URL検査で英語・日本語のAPIページから各1件とベンチマークページを確認します。本番ホスト上のHTTPステータス、インデックス状況、検索・回答への掲載はローカル検証とは別に確認できます。[URL検査ツール](https://support.google.com/webmasters/answer/9012289)

## 画像

ロゴは [mark.png](assets/mark.png)、共有カードは [social.png](assets/social.png) です。[カードの組版](social.html)をChromiumで1200 × 630 CSSピクセル、デバイス倍率1で撮影すると同じ画像を作れます。ロゴ左側の飾り文字は使わず、マーク単体で組版しています。

ロゴには内蔵のImageGenを使いました。生成時の指示は次のとおりです。

> Create a single original logo symbol for MeatMotion, a Unity tween animation library. A bold forward-leaning lowercase m formed by folding a single thick salmon-coral strip (#ff715e) in two tight arches, like two adjacent animation curves. Two short cream marbling inlays on the leading edge suggest a cut of meat in a playful abstract way. Compact, striking professional sports timing equipment / vintage Japanese print identity. Flat solid colors, confident silhouette, no enclosing shape, no shadow, no text, no words, no background, no gore. Centered square transparent logo, ample but small margin, reads at 32px.

## リリース時の校正

日本語はyomiyasu、英語はhumanizerで読み直します。実装・計測値・既知の差を変更したときは、README、導入例、移行ガイド、英語ガイドを同じ版で照合します。互換表の宣言数とテスト件数は別々に数えます。
