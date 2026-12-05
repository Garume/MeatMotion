# Unityで動かす

Unity 6.3以降の3Dシーンで、Cubeを0.4秒かけて右へ5単位動かします。

## パッケージを追加する

1. [MeatMotionのUPMパッケージをダウンロード](../downloads/meatmotion.tgz)します。
2. Unityで **Window → Package Management → Package Manager** を開きます。
3. 左上の **＋ → Install package from tarball** でダウンロードした `.tgz` を選びます。

Gitから入れる場合は、**Install package from git URL** に `https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion` を入力します。ソース一式が手元にある場合は、**Install package from disk** で `src/MeatMotion/Assets/MeatMotion/package.json` を選べます。Burst、Collections、MathematicsはPackage Managerが解決します。独自のasmdefを使うプロジェクトでは、スクリプトのアセンブリ参照に `MeatMotion` を追加してください。

## Cubeを動かす

Hierarchyで **3D Object → Cube** を作ります。次のコードを `MoveCube.cs` として保存し、CubeにアタッチしてPlayを押してください。Inspectorでは、TransformのPosition Xが0から5に変わります。

```csharp
using MeatMotion;
using MeatMotion.Extensions;
using UnityEngine;

public sealed class MoveCube : MonoBehaviour
{
    void Start()
    {
        MMotion.Create(0f, 5f, 0.4f)
            .BindToLocalPositionX(transform)
            .AddTo(gameObject);
    }
}
```

`AddTo(gameObject)` はオブジェクトの破棄に合わせてTweenを終了させます。別の軸や透明度も同じ時間軸で動かす場合は、[シーケンス](sequence.md)にまとめます。

[公開APIを引く](api.md) · [更新タイミングを選ぶ](clocks.md) · [完了待ちとキャンセル](await.md)
