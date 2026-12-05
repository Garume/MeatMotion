# MeatMotion

移動とフェードを重ね、ひとつのハンドルで演出全体をシークできます。このページのスライダーで動きを試せます。ベンチマークでは、7つのライブラリでTweenを作る時間と動かす時間を比較しました。

[Unityで試す](start.md) · [測定条件を見る](benchmark.md) · [LitMotionから移行する](migration.md)

## 2.5秒のシーケンス

マークが右へ移動する間に透明度が上がり、少し遅れて縮みます。1.5秒で折り返し、元の位置に戻ります。スライダーを動かすと、Unityで記録した各時刻の状態を確認できます。

<!-- sequence -->

[このシーケンスの組み方](sequence.md)

## 最初のTween

```csharp
MMotion.Create(0f, 5f, 0.4f)
    .BindToLocalPositionX(transform);
```

GameObjectのローカルX座標が0から5まで動きます。[実行できるスクリプト](start.md)には、必要な名前空間とUnityでの操作も載せています。
