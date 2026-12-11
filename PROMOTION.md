# Launch kit

Everything below is ready to paste. The repository has the README, benchmarks, docs, OpenUPM listing, release and discussions in place; what is left is to put it in front of people.

One rule for the day: reply to comments faster than you post.

## 1. Before the first post

- [ ] Upload `docs/assets/social.png` (1200×630) at **Settings → General → Social preview**. It is already used as the docs OG image, and every share of the repo URL will show it.
- [ ] Pin the [welcome discussion](https://github.com/Garume/MeatMotion/discussions/3).
- [ ] Confirm https://openupm.com/packages/com.garume.meat-motion/ resolves and `0.2.0` is installable.
- [ ] Record a 15-second capture: start **Tools → MeatMotion → Sequence Preview**, drag the slider back and forth. This is the clip for X, Bluesky and Reddit.
- [ ] Keep the reply to "why not LitMotion/PrimeTween" short: seekable sequences, Burst, a median frame of 1.73 ms against 2.29 ms for LitMotion 2.0.2 with 64k float tweens in one Release-player comparison, MIT, and a migration guide. Link, do not argue.

## 2. Timing

Spread channels over four days so each post gets its own window:

| Day | Time | Channel |
| --- | --- | --- |
| Tue | 09:00 US Eastern | Show HN, then r/Unity3D |
| Wed | 09:00 JST | Zenn article (Japanese) |
| Thu | 09:00 US Eastern | X thread (English) + Bluesky |
| Fri | 12:00 JST | Unity Forum thread + Discord |

Reddit and HN peaks are on weekdays, US morning. Do not post two English channels in the same hour.

## 3. Copy

### Show HN

Title:

```
Show HN: MeatMotion – seekable tween sequences for Unity with a LitMotion-compatible API
```

URL: `https://github.com/Garume/MeatMotion`

Maker comment, post immediately after submitting:

> I like LitMotion's API and wanted to keep it while lowering the cost of running tens of thousands of tweens at once, and to scrub whole UI sequences from a single handle.
>
> It keeps the LitMotion 2.0.2 API (`MMotion.Create`, the `BindTo*` extensions, sequences), so common calls move over with small changes: `LMotion` → `MMotion`, namespaces and assembly references. The float builder is a different type, explicit extension class names and serialized type names differ, and a setter that seeks another tween in the same frame can see a different time; the migration guide lists them. The 149 ported upstream tests pass.
>
> The update path runs in Burst jobs. Median whole-frame time with 64,000 float tweens is 1.727 ms against 2.292 ms for LitMotion 2.0.2 (one machine, Mono Release player, three launches, rendering included). The harness and every result are in `benchmarks/TweenComparison`; a same-API audit against LitMotion on Mono, IL2CPP and CoreCLR is in `benchmarks/Audit`.
>
> Some rows are slower than LitMotion: 64,000 Vector3 tweens that are recreated or loop with delays (up to 7%), and creation plus the first update for 64,000 Vector3 and Color tweens (up to 1.6×). MeatMotion also keeps more managed memory per value tween; the benchmark page lists those rows too.
>
> Unity 6.3+ only, MIT. Happy to answer anything about the scheduler, the page layout or the benchmark setup.

### r/Unity3D

Title:

```
MeatMotion – open-source, seekable tween sequences for Unity 6.3+, with a LitMotion-compatible API
```

Body:

> I maintain MeatMotion, a tween library for Unity 6.3+. It is MIT, on OpenUPM and on GitHub.
>
> The part I use most: a whole sequence is one handle, and setting `sequence.Time` moves every child to that moment. `Append`, `Join` and `Insert` build the timeline. Scrubbing a menu open/close or replaying a recorded HUD effect is a single assignment.
>
> If you use LitMotion, common calls move over with `LMotion` → `MMotion`, namespaces and assembly references; the float builder type, explicit extension class names and serialized type names differ (migration guide). All 149 ported tests pass.
>
> Tweens are evaluated in pages by Burst-compiled kernels. At 64,000 float tweens the median frame was 1.727 ms vs 2.292 ms for LitMotion 2.0.2 (one machine, Mono Release player, rendering included); the comparison project is in the repo. At ten UI tweens the difference alone is not a reason to move.
>
> Repo: https://github.com/Garume/MeatMotion — feedback welcome, especially on the compatibility surface.

Flair: **Show Off** (or **Resources/Tutorial** if the sub requires it).

### X, English thread

Attach the 15-second GIF to post 1.

1. `Unity tweens you can scrub like a timeline. MeatMotion is MIT, built on Burst, with a LitMotion-compatible API. Unity 6.3+.`
2. `One handle owns the sequence. Append/Join/Insert build it, then sequence.Time seeks every child at once, forward or back.` (short code image)
3. `Coming from LitMotion? Most calls move over with LMotion → MMotion, namespaces and asmdef references. 149 ported tests pass; the migration guide lists what differs.`
4. `GitHub + OpenUPM: https://github.com/Garume/MeatMotion` #unity3d #gamedev

### X, Japanese

1. `UnityのtweenをタイムラインのようにシークできるMeatMotionを公開しました。Burstジョブ実装、MIT、LitMotion 2.0.2互換。タイムラインは1つのハンドルが持ち、sequence.Timeで全子を一括シークできます。`
2. `LitMotionからは、LMotion→MMotion、名前空間、asmdefの参照を変えれば多くのコードが動きます。移植したテスト149件は通過済みで、違う点は移行ガイドにまとめています。`
3. `GitHub: https://github.com/Garume/MeatMotion #Unity #ゲーム開発`

### Bluesky

> Released MeatMotion: seekable tween sequences for Unity 6.3+, Burst-backed, MIT, LitMotion-style API. One handle owns a sequence; `sequence.Time` scrubs every child. https://github.com/Garume/MeatMotion

### Mastodon (mastodon.gamedev.place)

Same text as Bluesky, plus `#Unity3D #GameDev`.

### Unity Forum

Subforum: **Assets and Asset Store → Tools** (or the best fit for the current layout).

Title: `MeatMotion – seekable tween sequences, LitMotion-compatible (open source)`

Body: the r/Unity3D body, with the GIF embedded and the install block:

```json
"scopedRegistries": [{ "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.garume"] }],
"com.garume.meat-motion": "0.2.0"
```

### Unity Discord

Post the GIF in **#showcase** (or the code-sharing channel) with two sentences and the repo link. Answer in the thread, do not repost.

### Zenn article (Japanese)

Title: `UnityのTweenをタイムラインのようにシークする ― MeatMotion`

Outline:

1. 何を作ったか（1ハンドルでシーケンスをシーク、Burst、MIT）
2. コード例（`MSequence.Create()`、`Insert`、`handle.Time = 1.25`）— 実際に動くGIFを必ず添える
3. LitMotion 2.0.2との互換範囲（多くのコードは改名・名前空間・asmdefの参照で移行できる。floatビルダーの型、明示的な拡張クラス名、保存済みの型名、同じフレームの後続Tweenをシークするsetterの挙動は違う。149テスト通過）
4. 計測（Releaseプレイヤー、64,000件で1.727 ms / 2.292 ms、ハーネスへのリンク、小規模では差が小さいこと、予約なしの作成とメモリでは LitMotion に負ける行があること）
5. 導入（OpenUPM、Git URL、Unity 6.3+）
6. おわりに（Issue歓迎、MIT）

Zenn は「自分のプロダクト紹介」枠として問題ありません。Qiita に同日投稿する場合は、導入部分を省いてベンチマーク手順の記事として書き分けます。

## 4. After each post

- [ ] Answer every comment in the first hour with a concrete reply.
- [ ] Put the OpenUPM link in the first reply, not only the repo.
- [ ] Turn any bug report into an issue the same day.
- [ ] If a post dies at under 10 points in an hour, edit the title once rather than reposting.

## 5. Don'ts

- No star-for-star asks in the first comment. Say what it does, and only mention stars if asked.
- Do not claim DOTween or PrimeTween are slow in general; quote the workload (64k tweens, Release player) and link the harness.
- Do not say MeatMotion is faster than LitMotion in general. Name the workload, the runtime and the conditions, and say where it is slower (64,000 recreated or looping Vector3 tweens, creation plus the first update for many Vector3 and Color tweens, the first use of a code path, managed memory).
- Do not cross-post the same text verbatim to two subreddits in one hour; Reddit flags it.
- Do not compare against a Development-player measurement; the current numbers are Release.
