# シーケンスを組む

`Append` は前の区間の後にTweenを置き、`Join` は直前に追加した区間と同時に開始します。`Insert` にはシーケンス先頭からの秒数を指定します。

## 移動して戻る

[トップのデモ](index.md)では、次の順に動きます。時刻はすべて秒です。

| 操作 | 開始 | 終了 | 値 |
| --- | ---: | ---: | --- |
| Append | 0.00 | 1.00 | Xが0から1へ移動 |
| Join | 0.00 | 0.60 | 透明度を0.2から1へ |
| Insert | 0.75 | 1.50 | スケールを1から0.4へ |
| AppendInterval | 1.00 | 1.50 | 戻り始めるまで待機 |
| Append | 1.50 | 2.50 | Xが1から0へ移動 |

`Insert` は次の `Append` の開始位置を動かしません。表の待機区間でも、先に挿入したスケールのTweenは進みます。Unityプロジェクトの **Tools → MeatMotion → Sequence Preview** で同じ例を開けます。このメニューはサンプルプロジェクトに含まれます。

## 自分のGameObjectに適用する

次の例ではローカルX座標を5まで動かし、0.5秒待って0に戻します。`using MeatMotion;` と `using MeatMotion.Extensions;` を追加し、MonoBehaviourの `Start()` に貼り付けてください。

```csharp
var sequence = LSequence.Create()
    .Append(MMotion.Create(0f, 5f, 1f).BindToLocalPositionX(transform))
    .AppendInterval(0.5f)
    .Append(MMotion.Create(5f, 0f, 1f)
        .WithImmediateBind(false)
        .BindToLocalPositionX(transform))
    .Run();
sequence.AddTo(gameObject);
```

通常はBindした時点で開始値を書き込みます。戻りのTweenで `WithImmediateBind(false)` を指定すると、シーケンスを組んだ瞬間にXが5に飛ぶのを防げます。再生中は親ハンドルの `Time` でシークでき、`Cancel()` を呼ぶとその時点の値で止まります。
