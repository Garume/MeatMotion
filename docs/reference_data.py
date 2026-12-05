"""Load API annotations and describe families of bindings with the same semantics."""
import csv
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent / "reference"


def read_notes(name, fields):
    with (HERE / (name + ".tsv")).open(encoding="utf-8", newline="") as stream:
        rows = list(csv.DictReader(stream, delimiter="\t"))
    result = {}
    for row in rows:
        key = tuple(row[f] for f in fields)
        if key in result or not row["ja"] or not row["en"] or None in row:
            raise ValueError(f"Invalid {name} annotation: {key}")
        result[key] = (row["ja"], row["en"])
    return result


TYPES = read_notes("types", ["id"])
MEMBERS = read_notes("members", ["scope", "member"])
PARAMETERS = {name: note for (names,), note in read_notes("parameters", ["names"]).items()
              for name in names.split()}


def argument_note(t, m, p, lang):
    idx = int(lang == "en")
    name = p["name"]
    if name == "useMovePosition" and m["name"] == "BindToRotation":
        return PARAMETERS["useMoveRotation"][idx]
    if name in PARAMETERS:
        return PARAMETERS[name][idx]
    if name == "enabled":
        return ("この設定を有効にするかを指定します。", "Whether to enable this setting.")[idx]
    if name == "action" or name == "callback":
        if m["name"] == "Bind":
            return PARAMETERS["setter"][idx]
        return member_note(t, m["name"], lang)
    if name == "name":
        return ("対象プロパティの名前。", "Name of the target property.")[idx]
    if name == "result":
        return ("取り出したノードの出力先。", "Receives the popped node.")[idx]
    if name in ("obj", "other", "a", "b"):
        return ("等値比較の対象。", "Operand for the equality comparison.")[idx]
    if name == "target" and short_id(t) == "MotionHandleExtensions":
        return ("Tweenの寿命を結び付けるオブジェクト。", "Object to which the motion lifetime is linked.")[idx]
    if name == "target" and short_id(t) == "LocalPositionTweens":
        return ("座標を更新するTransform。", "Transform whose position the batch updates.")[idx]
    if name == "item":
        return ("コレクションが扱う要素。", "Entry operated on by the collection.")[idx]
    if group_name(t).startswith("Extensions.") and m["name"].startswith("BindTo"):
        return (f'値を適用する対象（{p["type"]}）。', f'Target {p["type"]} that receives the update.')[idx]
    return ""


def short_id(t):
    return t["id"].removeprefix("MeatMotion.")


def type_note(t, lang):
    key = short_id(t)
    idx = int(lang == "en")
    if (key,) in TYPES:
        return TYPES[(key,)][idx]
    if key.startswith("MotionLoopRunners."):
        phase = key.split(".")[-1]
        return (f"Unityの{phase}フェーズにMeatMotionが挿入した更新処理を識別するマーカー型です。",
                f"Identifies MeatMotion's inserted update entry in the Unity {phase} phase.")[idx]
    if key.startswith("Adapters."):
        value = key.split(".")[-1].removesuffix("MotionAdapter")
        if value.endswith(("Punch", "Shake")):
            style = "Punch" if value.endswith("Punch") else "Shake"
            value = value.removesuffix(style)
            return (f"{style}の初期値と強さから、指定時刻の{value}値を計算します。",
                    f"Compute the {value} sample for a {style.lower()} tween from its starting value and strength.")[idx]
        if value.startswith("FixedString"):
            return (f"{value}の始点と終点から、現在の進捗に合わせた文字列を計算します。StringOptionsでスクランブルとリッチテキストを設定できます。",
                    f"Sample a {value} text tween at the current progress. StringOptions controls scrambling and rich text.")[idx]
        if value in ("Int", "Long"):
            return (f"補間した値をIntegerOptionsの丸め規則に従って{value}値に変換します。",
                    f"Interpolate and round the result to {value} using IntegerOptions.")[idx]
        if value == "Quaternion":
            return ("Quaternion.LerpUnclampedで開始回転と終了回転を補間します。",
                    "Interpolate rotations with Quaternion.LerpUnclamped.")[idx]
        if value == "Rect":
            return ("Rectの位置とサイズをそれぞれ補間し、新しいRectを返します。",
                    "Interpolate position and size separately and return the resulting Rect.")[idx]
        return (f"始点と終点の{value}値をイーズ適用後のProgressで線形補間します。",
                f"Linearly interpolate the {value} endpoints at the eased Progress.")[idx]
    raise ValueError("Missing type description: " + key)


def group_name(t):
    key = short_id(t)
    if key in ("FloatMotionBuilder", "MotionBuilder`3"):
        return "builder"
    if key in ("MotionHandle", "MotionHandleExtensions"):
        return "handle"
    if key in ("Collections.NativeAnimationCurve", "Collections.UnsafeAnimationCurve"):
        return "nativecurve"
    if key in ("R3MotionExtensions", "UniRxMotionExtensions"):
        return "observables"
    return key


def section(t):
    key = short_id(t)
    path = t["declarations"][0]["source"]["path"]
    if key.startswith("Editor.") or "Diagnostics/" in path:
        return ("Editorと診断", "Editor and diagnostics")
    if key.startswith("Extensions.") or key == "LocalPositionTweens":
        return ("Unityへのバインド", "Unity bindings")
    if "Integrations/" in path:
        return ("外部ライブラリ", "Integrations")
    if key.startswith(("Adapters.", "Collections.", "MotionUpdateJob")) or key == "ManagedMotionData":
        return ("アダプター・コレクション・Job", "Adapters, collections and jobs")
    if "Scheduling/" in path or key == "MotionWorld":
        return ("スケジューラ", "Scheduling")
    if key.startswith(("MotionHandle", "CompositeMotion", "MotionAwait", "CancelBehavior", "DisposeBehavior", "LinkBehavior")):
        return ("ハンドルと寿命", "Handles and lifetime")
    if "Sequence" in key:
        return ("シーケンス", "Sequences")
    return ("Tweenと設定", "Tweens and settings")


def easing_note(name, idx):
    if name == "Linear":
        return ("時間に比例する進捗です。入力0.5に対して0.5を返します。",
                "Linear progress. An input of 0.5 gives 0.5.")[idx]
    if name == "CustomAnimationCurve":
        return ("UnityのAnimationCurveを使う設定です。ビルダーにはWithEase(curve)で実際のカーブを渡します。",
                "Use a Unity AnimationCurve. Supply the actual curve through WithEase(curve).")[idx]
    part = re.fullmatch(r"(InOut|Out|In)(Sine|Quad|Cubic|Quart|Quint|Expo|Circ|Elastic|Back|Bounce)", name)
    if not part:
        return ""
    direction, curve = part.groups()
    families = {"Sine": ("正弦", "sine"), "Quad": ("2次", "quadratic"), "Cubic": ("3次", "cubic"),
                "Quart": ("4次", "quartic"), "Quint": ("5次", "quintic"), "Expo": ("指数", "exponential"),
                "Circ": ("円弧", "circular"), "Elastic": ("弾性振動", "elastic"), "Back": ("オーバーシュート", "overshoot"),
                "Bounce": ("バウンド", "bounce")}
    directions = {"In": ("開始側", "the start"), "Out": ("終了側", "the end"), "InOut": ("開始側と終了側の両方", "both ends")}
    return (f"{families[curve][0]}曲線を{directions[direction][0]}に適用した進捗です。",
            f"Apply the {families[curve][1]} easing shape at {directions[direction][1]} of the interval.")[idx]


def binding_note(owner, name, idx):
    prop = name.removeprefix("BindTo")
    if owner == "Extensions.TransformMotionExtensions":
        match = re.fullmatch(r"(LocalPosition|Position|LocalEulerAngles|EulerAngles|LocalScale|LocalRotation|Rotation)([XYZ]*)", prop)
        if match:
            field, axes = match.groups()
            target = "Transform." + field[0].lower() + field[1:]
            if axes == "XYZ":
                return (f"同じfloat値を{target}のX・Y・Zすべてに書き込み、均一に拡縮します。",
                        f"Assign the same float to all three components of {target} for uniform scaling.")[idx]
            if axes:
                return (f"{target}の{axes}成分を更新します。指定していない成分は書き込み時の値を保ちます。",
                        f"Update the {axes} components of {target}, preserving the other components at write time.")[idx]
            return (f"補間値を{target}に書き込みます。座標系はこのUnityプロパティの定義に従います。",
                    f"Assign each interpolated value to {target} in that Unity property's coordinate space.")[idx]
    if owner.endswith(("RigidbodyMotionExtensions", "Rigidbody2DMotionExtensions")):
        rotation = prop == "Rotation"
        method = "MoveRotation" if rotation else "MovePosition"
        direct = "rotation" if rotation else "position"
        axes = prop.removeprefix("Position") if not rotation else ""
        detail = (f"{axes}以外の成分は現在値を保ちます。", f" Other components retain their current values; only {axes} changes.") if axes else ("", "")
        return (f"既定では{method}で物理ボディを更新します。bool引数をfalseにすると{direct}へ直接代入します。" + detail[0],
                f"Use {method} by default. Pass false to assign {direct} directly." + detail[1])[idx]
    if prop in ("MaterialFloat", "MaterialInt", "MaterialColor") or prop.startswith("VisualEffect"):
        return (f"{prop}の対象プロパティを名前または整数IDで選びます。名前指定は登録時にShader.PropertyToIDで変換します。",
                f"Choose the {prop} property by name or integer ID. The name overload resolves Shader.PropertyToID when binding.")[idx]
    if prop.startswith("TMPChar"):
        if prop == "TMPCharScaleXYZ":
            return ("charIndexで指定した文字の3軸のスケールを同じfloat値に設定します。",
                    "Set all three scale components of the glyph at charIndex to the same float.")[idx]
        return (f"charIndexで指定した文字の{prop.removeprefix('TMPChar') or '描画データ'}を更新します。文字番号と対象テキストはバインド時に渡します。",
                f"Update {prop.removeprefix('TMPChar') or 'glyph data'} on the glyph at charIndex in the bound text.")[idx]
    if prop in ("Text", "Progress", "Weight", "UnityLogger", "Alpha", "FillAmount"):
        return {
            "Text": ("補間した文字列や数値をテキストに反映します。数値の書式を指定する形式ではformatを渡します。", "Write interpolated text or a formatted numeric value to the text component."),
            "Progress": ("IProgress<TValue>.Reportに各補間値を渡します。", "Call IProgress<TValue>.Report with each sampled value."),
            "Weight": ("レンダーパイプラインのVolume.weightに補間したfloatを設定します。", "Assign each sampled float to the render pipeline Volume.weight."),
            "UnityLogger": ("各補間値をUnityロガーへ出力します。loggerを指定しない形式はDebug.unityLoggerを使います。", "Log each sample using the supplied logger, or Debug.unityLogger if none is supplied."),
            "Alpha": ("CanvasGroup.alphaにfloatをバインドし、グループの表示をフェードさせます。", "Bind a float to CanvasGroup.alpha to fade the group."),
            "FillAmount": ("Image.fillAmountにfloatをバインドします。", "Bind a float to Image.fillAmount.")
        }[prop][idx]
    rgba = re.fullmatch(r"(Color|StyleColor|StyleBackgroundColor)([RGBA])", prop)
    if rgba:
        color, component = rgba.groups()
        return (f"{color}の{component}チャンネルだけを更新し、残りの色成分は現在値を保ちます。",
                f"Update only the {component} channel of {color}, retaining the other color components.")[idx]
    return (f"対象の{prop}に補間値を書き込むTweenを登録し、MotionHandleを返します。",
            f"Schedule a tween that writes the interpolated value to {prop} on the bound target and return its MotionHandle.")[idx]


def member_note(t, name, lang):
    key = short_id(t)
    idx = int(lang == "en")
    for scope in (key, group_name(t)):
        if (scope, name) in MEMBERS:
            return MEMBERS[(scope, name)][idx]
    field_scopes = {"MotionSettings`2", "ManagedMotionData", "MotionUpdateJob`3.Motion", "IntegerOptions",
                    "PunchOptions", "ShakeOptions", "StringOptions", "Extensions.TMPMotionCharacter"}
    if key in field_scopes and ("fields", name) in MEMBERS:
        return MEMBERS[("fields", name)][idx]
    if key in ("Ease", "Easing", "EaseUtility"):
        return easing_note(name, idx)
    if key.startswith("Collections.") and name in ("NativeAnimationCurve", "UnsafeAnimationCurve"):
        return ("指定したAllocatorでカーブを作ります。AnimationCurveを渡す形式では、そのキーとWrapModeをコピーします。",
                "Allocate curve storage. The overload taking an AnimationCurve also copies its keys and wrap modes.")[idx]
    if key == "MMotion.String":
        size = name.removeprefix("Create")
        return (f"FixedString{size}の始点と終点と秒数を指定して文字列Tweenを作成します。",
                f"Create a text tween from FixedString{size} endpoints and a duration in seconds.")[idx]
    if name == "Create":
        if key == "MMotion":
            return MEMBERS[("factory", name)][idx]
        if key in ("MSequence", "LSequence", "MMotion.Shake", "MMotion.Punch"):
            return type_note(t, lang)
    if key.startswith("Adapters.") and name == "Evaluate":
        return ("開始値・終了値・オプションを参照で受け取り、contextに対応する補間値を返します。",
                "Read endpoints and options by reference and return the sampled value for the evaluation context.")[idx]
    if key.startswith("Extensions.") and name.startswith("BindTo"):
        return binding_note(key, name, idx)
    if key == "MotionScheduler":
        if name == "DefaultScheduler":
            return ("スケジューラを指定しなかった場合に使用する登録先を取得・設定します。", "Get or set the scheduler used when none is specified.")[idx]
        if name == "Manual":
            return ("既定のManualMotionDispatcherの手動更新に登録します。", "Schedule into the default ManualMotionDispatcher.")[idx]
        phase = name.removesuffix("IgnoreTimeScale").removesuffix("Realtime")
        clocks = ("非スケール時間", "unscaled time") if "IgnoreTimeScale" in name else (
            ("実時間", "real time") if "Realtime" in name else ("スケール時間", "scaled time"))
        return (f"PlayerLoopの{phase}で{clocks[0]}を使って更新します。",
                f"Update in the {phase} phase using {clocks[1]}.")[idx]
    if name in ("Equals", "GetHashCode", "ToString", "operator ==", "operator !="):
        return {"Equals": ("同じ値を表すか比較します。", "Compare for value equality."),
                "GetHashCode": ("等値比較に対応するハッシュコードを返します。", "Return the hash code used with value equality."),
                "ToString": ("値の文字列表現を返します。", "Return the string representation."),
                "operator ==": ("同じハンドルか比較します。", "Test whether the handles identify the same motion."),
                "operator !=": ("異なるハンドルか比較します。", "Test whether the handles identify different motions.")}[name][idx]
    return ""
