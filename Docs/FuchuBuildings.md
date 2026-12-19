# 府中市の3D建物データ

[国土交通省 Project PLATEAU](https://www.mlit.go.jp/plateau/) の「3D都市モデル（Project PLATEAU）府中市（2025年度）」を使用しています。配布元はG空間情報センターです。建物の3D Tilesには配布元が提示するライセンスのうち [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.ja) を適用しています。

配布データの `13206_fuchu-shi_pref_2025_citygml_1_op_bldg_3dtiles_lod2_no_texture` から、写真のない建物データを収録しました。`tileset.json` と `data/*.b3dm` の内容は原本と同一です。ゲーム内の発光表現と領域ごとの色付けは描画時に適用します。

## Unityでの使用

`Assets/StreamingAssets/FuchuBuildings/` に管理ファイルと252タイルが入っています。通常のGitで取得でき、Git LFSは不要です。Unity EditorとWindows版では、シーンの `FuchuBundledBuildings` が `Application.streamingAssetsPath` を基準にCesiumの読み込み先を設定します。Unityに表示されるファイルURLはPCごとに異なります。
