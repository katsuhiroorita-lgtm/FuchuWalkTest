# 府中駅前・環境素材の試作

## 適用範囲

SampleScene の Cesium ルート基準で X=100～260m、Z=-280～-140m の駅南側の試作区画。約160×140m。`FuchuStationSurfaces.Block` で範囲を固定している。

- 既存の `FuchuLocalRoads_1000m` の範囲内だけ、アスファルトを6m単位で投影。
- 既存DEM地形のうち、道路ポリゴンの外側約2mの帯だけ、歩道素材を4m単位で投影。これは見た目の舗装帯であり、歩道形状・経路や当たり判定を追加するものではない。
- 区画内の16棟の既存外壁プレビュー面に4m単位で外壁素材を投影。高さ12m以上を商業外装、それ未満を住宅外装とする試作分類。用途データによる正式分類ではない。窓・窓枠と実建物の既存テクスチャは維持。建物全周を新規に作り直す処理は行わない。
- 短い青白い発光は32mごとの細い帯に限定し、領域色・歩行線・建物効果の玉より低輝度とした。

素材は `FuchuWalkTest-ConceptArt/Digital-Fuchu-Surfaces` の独自生成PNGから導入。BaseColorはsRGB、発光マスクはLinear。Repeat、MipMap、512pxを使用する。

## 実装

`FuchuWalkController.Awake` から見た目だけのコンポーネントを初期化する。ソロ・オンラインとも同じ表示処理を使う。既存メッシュ、Collider、建物ID、所有権、移動、領域計算、地形高の変更はない。専用サーバーにはプレイヤー表示がないため導入されない。

元の材質を複製し、限定範囲のAlbedoだけを差し替える。新画像に従来の暗い色係数を重ねない。範囲外は元のAlbedoを使用する。URP Litの照明、影、深度パスを使用し、窓材質は置き換えない。取得済み建物の領域色は既存の所有権表示が優先する。

範囲・投影種別は対象RendererのMaterialPropertyBlockで渡す。URP Litの固定バッファに含まれない追加定数を、別の道路・外壁のバッチで共有しないためである。対象は道路・地形と16面だけ。道路外縁マスクの生成は初期化時の1回で、追加の毎フレーム検索・更新はない。区画外では追加テクスチャのサンプリングを省略する。

## 確認方法

Unity 6000.3.27f2。ユーザーが開いているエディターと分離したローカル検証コピーで、実際の `SampleScene` をPlay Modeで実行。元のローカル3D Tilesを読み込み、通常のソロゲームを開始した。

`Fuchu Walk > Validate Station Surfaces (Play Mode)` で再実行できる。現在のシーンをSampleSceneへ切り替えてPlay Modeへ入るため、手動実行時は編集中のシーンを保存してから使用する。確認終了時にはPlay Modeを終了する。バッチ実行は終了コード0/1で結果を返す。

- ゲーム本体の時間・照明を12時と23時に設定し、上空・斜め上空・街路のカメラから保存。
- 既存の領域確定処理で5人それぞれに別の8×8mの囲みを作り、通常のGPU領域描画と歩行線を表示。
- 区画を取得する追加の囲みを作り、外壁プレビューが実際に取得色へ切り替わることを検証。
- C#ゲーム本体とEditorコードのコンパイル、および実描画後のシェーダーエラーを確認。

画像はPlay Modeの実シーンを検証カメラで描画したPNGであり、HUDを含まない。検証用の囲みや時刻はシーンファイルへ保存していない。

最終結果：C#ゲーム本体・Editorのコンパイル成功、実ゲームの確認完了、描画後のシェーダーエラーなし。16面への素材適用、昼夜の5色の確定領域・歩行線、窓明かりと建物効果の玉、取得後の建物色の優先表示を画像で確認した。実行記録は `Verification.txt`。

## 保存画像

- `day-context.png` / `night-context.png`：街区全体。
- `day-claims.png` / `night-claims.png`：上空からの5色の確定領域と歩行線。
- `day-street.png` / `night-street.png`：街路からの素材・窓明かり・建物効果の玉。
- `day-owned.png` / `night-owned.png`：建物取得後の領域色。

## 変更ファイル

- `Assets/Scripts/FuchuWalkController.cs`：見た目の初期化を1行追加。
- `Assets/Scripts/FuchuStationSurfaces.cs`：限定範囲への材質適用と歩道表示用マスク。
- `Assets/Resources/FuchuStationSurface.shader`：メートル単位の投影、範囲制限と低輝度発光。
- `Assets/Resources/StationSurfaces/`：5枚のPNGとインポート設定。
- `Assets/Editor/FuchuStationSurfaceValidation.cs`：任意実行のPlay Mode検証。
- `Docs/StationSurfaces/`：このメモ、実行記録と8枚の確認画像。

各Unityアセットの `.meta` も追加。先行する領域判定の変更はそのまま保持している。

## 未確認事項

複数PCを接続したオンライン実機、スタンドアロンビルドでの表示、長時間の性能、全天候は未確認。オンライン表示は共通コードで対応するが、接続実機での確認を代替するものではない。範囲拡大と建物全周への展開は今回の対象外。

初回検証コピーの起動時、Unity Searchの検索DB初期化例外が記録された。今回追加した実行コードの例外ではなく、Play Modeの確認は継続できた。Cesium ionへの接続は使用せず、ローカル3D Tilesで確認した。
