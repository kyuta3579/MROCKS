// AssemblyInfo: internal な差し替え口を EditMode テストへ公開する。
//
// asmdef には InternalsVisibleTo を書く項目が無いため、C# の [assembly: ...] で宣言する必要がある。
// assembly 属性はファイル内で「using の次・他の要素より前」に置く制約があるため、
// namespace ブロックの中には書けない（CS1730 になる）。
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MROCKS.Tests.EditMode")]
