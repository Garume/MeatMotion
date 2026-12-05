<!-- ja -->
## 同じイーズをTweenの外で評価する

`using MeatMotion;` を追加します。OutQuadは区間の前半で速く進み、正規化時間0.5に対する値は0.75です。

<!-- en -->
## Sample an ease without scheduling

Add `using MeatMotion;`. OutQuad advances faster in the first half of the interval. At normalized time 0.5 its progress is 0.75.

<!-- code -->
```csharp
float progress = EaseUtility.OutQuad(0.5f);
```
