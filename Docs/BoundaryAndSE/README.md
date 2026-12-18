# 外縁の光の壁とSE

## 実装

既存のFuchuWalkCircularBoundary_1kmの64個のBoxColliderについて、内側の面にぴったり沿う表示用Meshを1個生成する。Colliderの形状・位置や既存の移動制限は変更しない。白色の半透明・両面表示・自己発光相当のUnlit表示で、控えめな横帯と明滅を加える。近くでははっきり、遠くでは薄く見える。ZWrite Off、影なし、新しいColliderなし。高低差に対応する高さは既存Colliderと同じ1000m。光の壁が夜間窓の自動生成対象にならないよう除外する。

SEはローカルプレイヤーにAudioSourceを1つ追加し、短い電子音6種類を初期化時に生成して再利用する。開始、領域拡大、回復アイテム取得、マーカー設置、住民との接触、終了。システム音量・ミュート・AudioListenerの設定は変更しない。ゲーム内AudioSource.volumeは0.35。同じSEは0.12秒以内の重複を抑える。外部の音源・通信・有料サービスは使わない。

ソロの回復は既存の回復処理から鳴らす。オンラインは近くの回復アイテムがサーバー確定で非表示になった際に鳴らす（4m以内、初回表示は除外）。この近傍判定では他プレイヤーが近くで取得した場合も聞こえる。マーカー音は設置リクエスト時。領域音は自分の確定面積が増加したとき。NPCの領域確定では鳴らさない。

## 確認

Unity 6000.3.27f2のSampleSceneを検証コピーでPlay Mode実行。64コライダーが保持され、表示メッシュ256頂点が内面に一致し、新Colliderが存在しないことを検証した。昼夜の境界を撮影。6音声のサンプルを読み出して無音でないこととクリッピングしないことを確認し、実ゲームのマーカー・回復・接触・領域確定・終了からの発火を検証した。開始を含め発火6回、AudioListener1個を記録。コンパイル成功、シェーダー修正後の実行は終了コード0。

実機のスピーカー／ヘッドホンでの聴感・音量バランス、複数PCオンライン、製品ビルドは未確認。発火検証は音声デバイスからの出力を録音して聴いた検証ではない。オンラインには共通表示・音声処理とアイテム状態のフックを実装しているが、接続実機確認を代替しない。

## 成果物

- boundary-day.png / boundary-night.png：実ゲーム内の検証カメラによる昼夜画像（HUDなし）。
- Fuchu SE Start.wav：開始。
- Fuchu SE Claim.wav：領域拡大。
- Fuchu SE Pickup.wav：回復アイテム取得。
- Fuchu SE Marker.wav：マーカー設置。
- Fuchu SE Hit.wav：住民との接触。
- Fuchu SE Finish.wav：終了。

WAVは試聴用にクリップの元データを書き出したもの。ゲーム内ではさらにAudioSourceの音量0.35が適用される。製品でWAVを重複ロードせず、同じ音を実行時に生成する。

変更：Assets/Scripts/FuchuGameFeedback.cs、Assets/Resources/FuchuBoundaryLight.shader（とそれぞれのmeta）、FuchuWalkController.cs、FuchuFlagMarkers.cs、FuchuNightWindowLights.cs、FuchuOnlineRecoveryView.cs、FuchuOnlineTerritoryView.cs。検証はAssets/Editor/FuchuStationSurfaceValidation.cs内のFuchuFeedbackValidation.Run。前からの領域判定や外壁・光の玉の変更は保持する。
