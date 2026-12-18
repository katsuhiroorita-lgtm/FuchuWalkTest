# マルチプレイの歩行線消失：調査とデバッグログ

## 確認できた条件

ホストのFuchuOnlineConnection.RecordHostPositionは、前回の記録から2秒を超える間隔があると線をリセットする。処理停止・通信断・パケット遅延でこの条件に到達する可能性がある。移動距離が「45m/s × ホスト側の記録間隔 + 0.75m」を超えた場合もリセットする。通信がまとめて届く等の影響が実際にあったかは、今回追加した距離・間隔・リセット理由のログで確認する必要がある。

オンラインのFuchuOnlineTerritoryStateには2,048点の上限があり、上限に達した状態で次の点を記録すると過去の未確定線を消去して新しい1点から始める。位置送信は最短0.05秒、点の間隔条件は0.3m。最大20点/秒なら約102秒で上限に達するが、速度・停止・フレーム数・囲み確定による点の整理で所要時間は変わる。時間そのものの上限ではない。

境界外、位置補正、試合終了、再接続・再戦の初期化でも線を消す。通常の囲み確定では、消費した部分を整理し保持した部分を再配信する。これらをログで区別する。

今回報告された実プレイの原因は未確定。遅延の2秒条件と点数上限はいずれも再現できたが、ユーザーの環境で同じ条件に到達したことを証明する既存記録はない。本対応は調査・記録の追加であり、消去条件・ゲームルール・通信プロトコルは変更していない。

## 使い方（製品ビルドでも利用可能）

1. 不具合を再現する前にESC → Option →「デバッグログを保存する」をONにする。初期値はOFF。選択は次回起動にも保存される。
2. 画面上部にDEBUGの記録状態を表示する。線が消えた直後にF8を押すと、印とその時点の状態を記録する。Optionの「不具合地点を記録」でも同じ操作ができる。
3. Optionの「ログ保存先をコピー」でフォルダーのパスをコピーし、エクスプローラーで開く。保存先はApplication.persistentDataPath/Diagnostics。UTC時刻とランダムな識別子を含むfuchu-*.jsonlが生成される。
4. ホスト（専用サーバーを含む）と、消失を見た参加者の両方で記録する。同じタイミングの各ファイルがあると、ホストが線を消したのか、参加者の表示だけの問題かを切り分けやすい。
5. 再現後はOFFにしてファイルを共有する。1回の記録は最大約8MiBで停止し、状態表示に上限を表示する。続ける場合はOFF→ONで新しいファイルを作る。過去のログは自動削除しない。

UIのない専用サーバーは起動引数 -fuchu-debug で有効にできる。引数のみの有効化はユーザー設定を書き換えない。

## 記録内容

- heartbeat / state：約1秒ごとの役割、ローカル位置・スロット、確定面積、メモリ割当、各スロットの点数・世代番号・同期Revision・線の先頭／末尾。
- frame-spike：unscaledDeltaTimeが100ms以上のフレーム。
- pose-reset：初回／明示リセット、2秒超の間隔、移動速度判定。間隔・距離・前後の位置を記録。
- authority-clear-trail：ホスト側の消去理由、消去前の点数・世代番号。
- authority-claim-trail：囲み確定後に保持した点数。
- local-reset-request / position-correction：ローカルのリセット要求や補正。
- snapshot-before / snapshot-after、resync-request、trail-revision-mismatch：全体同期と再同期の経過。
- received-trail-reset / render-trail-reset：受信による消去と描画側の再構築。
- trail-render-state：複製線の入力点数と実際のLineRendererの点数・enabled・active・bounds（約1秒間隔）。
- incident：F8等の手動印。
- Unityの警告・エラー・例外。

毎フレームの全位置データや都市全体のメッシュは保存しない。接続先IP、Relay参加コード、認証設定は独自項目として記録しない。Unity警告・エラー本文やスタックにローカルパス等が含まれることはある。記録はバッファして原則1秒ごとに保存し、F8・停止時には明示的にFlushする。書き込み失敗はゲームへ例外を返さず、状態表示で知らせる。デバッグ自体にも追加負荷はあり、性能比較時にはON/OFFの条件をそろえる。

## 再現・検証

Unity 6000.3.27f2、検証コピーのSampleSceneをPlay Modeで実行。外部サービスを使わず127.0.0.1:30786だけのローカルホストを起動した。

- オンラインStateへ2,048点を記録し、次の記録で2,048→1点になることを再現。
- 実際のホスト側RecordHostPositionへ2.5秒の記録間隔を注入し、2→1点になることを再現。
- 両方の原因、F8相当の印、警告がJSONLへ保存されることを確認。
- 250msの処理停止を検証コピーで発生させ、frame-spikeが記録されることを確認。
- 記録ON/OFFと約8MiBの容量停止を確認。終了コード0。
- ゲーム本体とEditorの最終C#コンパイル成功。後段で追加した描画状態の定期記録とOptionの高さ調整はコンパイルで確認。

Reproduction.jsonlは再現時の実ログ、Verification.txtとUnityVerification.txtは検証結果。通常の複数PC・Relay越しの遅延再現と製品ビルドでのUI操作は未確認。

## 変更ファイル

Assets/Scripts/FuchuDiagnostics.cs（とmeta）、FuchuWalkHud.cs、FuchuOnlineConnection.cs、FuchuOnlineTerritoryState.cs、FuchuOnlineTerritorySync.cs、FuchuOnlineMatch.cs、FuchuWalkingTerritory.cs。検証はAssets/Editor/FuchuStationSurfaceValidation.csのFuchuDiagnosticsValidation.Run。先行するグラフィック・光の玉・境界・SEの変更は保持している。
