# StationStudio

StationStudio is the part of Station Maker that works out the shape of a station: the 3D models, the paths people walk, and what fits where. It does not need the game.

- `Core/` is compiled into the mod. Everything is built in track coordinates (x to the right of the track, y up, z along the track) and then bent along the curve.
- `Preview/` is a separate program for development. It checks the shapes and draws them without starting the game. It is not part of the mod.
- `Core/recipes/` holds the colors and materials of the built-in variants.

Build the preview program with `dotnet build StationStudio/Preview -c Release` (.NET 10 SDK). `StationStudio.Preview check` checks the basic shapes, and `StationStudio.Preview freecheck` checks stations on free-form tracks.

## 日本語

StationStudio は、Station Maker のうち、駅の形を決める部分です。3D モデル、人の歩く経路、どこに何が収まるかを計算します。ゲームがなくても動きます。

- `Core/` は MOD に組み込まれます。すべてを線路を基準にした座標（x＝線路の右、y＝上、z＝線路の方向）で組み立ててから、カーブに沿って曲げます。
- `Preview/` は開発用の別のプログラムです。ゲームを起動せずに、形の検査と描画をします。MOD には入りません。
- `Core/recipes/` には、同梱しているパターンの色と素材が入っています。

プレビュー用のプログラムは `dotnet build StationStudio/Preview -c Release` でビルドします（.NET 10 SDK）。`StationStudio.Preview check` で基本の形を、`StationStudio.Preview freecheck` で自由な形の線路の駅を検査します。
