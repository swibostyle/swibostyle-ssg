# 原稿を確かめる（リンター）

書き出す前に、原稿そのものを見る。`SourceLinter` が受け持つ。

```sh
dotnet run -- lint     # 見つけたものを並べて終わる。誤りがあれば、終了コードは 1
```

```
Pages/xhtml/chapter-2.md(18,1): warning SSG101: A level 4 heading follows a level 1 heading. Go one level deeper at a time.
Pages/xhtml/chapter-2.md(20,1): error SSG103: 'none.md' leads to 'xhtml/none.md', and the content directory has no such file.
```

## 確かめる場所はふたつある

| | 見るもの | 言えること |
| --- | --- | --- |
| リンター（この文書） | 書き出す前の原稿 | 書いた人のファイルと行。文章そのものについての決まり |
| バリデーター（[本の書き出し](book.md) の `EpubChecker`） | 書き出したもの（`.epub`） | できあがりが規格に合うか |

どちらも、見つけたものを同じ型（`SiteDiagnostic`）で返す。ひとつの一覧に、両方を並べられる。

## 見つけたもの（SiteDiagnostic）

- 持つのは、ルールの識別子（`SSG101`）、重さ（`Info`・`Warning`・`Error`）、文、ファイル、行、桁。行と桁は 1 から数える。
- `ToString()` は、コンパイラーが出すのと同じ形（`ファイル(行,桁): warning 識別子: 文`）にする。
  エディターも、ビルドのサーバーも、この形の行を読んで、その場所を開ける。別の形式（SARIF など）は、まだ無い。
- `Write()` は、1 件を 1 行で書き、誤り（`Error`）が 1 件でもあったかを返す。止めるかどうかは、呼ぶ側が決める。

## プログラムの形

```csharp
var linter = SourceLinter.CreateDefault()
    .Add(new FrontMatterKeys(["htmlClass", .. EpubSpineItem.FrontMatterKeys]))
    .Add(new BookMarkup(), DiagnosticSeverity.Error);

if (args is ["lint"])
{
    return linter.CheckMarkdown("Pages", Book.Markdown).Write() ? 1 : 0;
}
```

- ルールは、ほかのものと同じく `Program.cs` で並べる。設定のファイルは持たない。
- `Add` は、同じ識別子のルールがあれば置き換える。重さは、ルールではなく、並べる側が決める（既定は `Warning`）。
  同じルールでも、ある本では誤り、別の本では注意、ということがあるため。`Remove("SSG102")` で外せる。
- ビルドの中でも同じものを呼べる。見本の本は、書き出す前に確かめ、誤りがあれば止まる。
  プレビューでは、止まった理由がページに出る。
- Markdown の読み方（ルビの記法など）は、サイトと同じ `MarkdownOptions` を渡す。構文木が、サイトが読むものと同じになる。

## ルール

ルールは、ひとつのインターフェース（`ISourceRule`）の小さなクラス。ファイルをひとつ受け取り、見つけたものを報告する。

```csharp
public sealed class LongParagraphs(int limit) : ISourceRule
{
    public string Id => "PROSE001";

    public void Check(SourceDocument document, SourceReport report)
    {
        foreach (var paragraph in document.Syntax.Descendants<ParagraphBlock>())
        {
            if (paragraph.Span.Length > limit)
            {
                report.Add(paragraph, $"The paragraph has {paragraph.Span.Length} characters; the limit is {limit}.");
            }
        }
    }
}
```

- `SourceDocument` が渡すのは、ファイルの名前、全文、メタデータの欄、構文木（Markdig のもの）、内容のディレクトリにあるファイルの一覧。
- 場所は、構文木の節を渡せば（`report.Add(node, …)`）、ファイルの行と桁に直る。メタデータの欄の分だけ、ずれを足している。
  メタデータの欄のキーは `report.AddAtKey(key, …)` で指す。
- 構文木は、サイトがページにするときと同じ手順で作る（字の間の改行を取り除くところまで同じ）。
- 構文木を Markdig の型のまま渡している。包み直すと、ルールが見られるものが、包んだ分だけになる。
  文章のルールは、段落・強調・ルビなど、細かいところまで見たい。

### はじめから入っているもの

| 識別子 | クラス | 見つけるもの | `CreateDefault` での重さ |
| --- | --- | --- | --- |
| `SSG100` | （リンター自身） | 読めないメタデータの欄 | 誤り |
| `SSG101` | `HeadingLevels` | 段を飛ばした見出し（`##` の次に `####`） | 注意 |
| `SSG102` | `SingleTitle` | 2 つ目の `#` の見出し | 注意 |
| `SSG103` | `LinkTargets` | 内容のディレクトリに無いファイルへの、相対のリンクと画像 | 誤り |
| `SSG104` | `FrontMatterKeys` | 誰も読まないメタデータのキー（綴りや大文字小文字の違い） | 注意 |
| `SSG151` | `BookMarkup`（EPUB のパッケージ） | 本に載せられないもの（`<script>`・`<form>`・`<iframe>` など、よそのホストの画像） | 入っていない。本が足す |

- `SSG103` は、ディレクトリの外へ出るリンク、`/` で始まるリンク、ディレクトリへのリンク（`/` で終わるもの、
  ディレクトリの名前、拡張子を省いた Markdown の名前）は見ない。
  その先に何があるかは、サイトの組み立て（`MapFiles` など）が決めることで、原稿だけからは分からない。
- `SSG104` が知っているのは、ライブラリが読むキーだけ。レイアウトが読むキーは、プロジェクトが教える。
  本の読む順番のキーは `EpubSpineItem.FrontMatterKeys` にある。
- 文章についてのルール（表記のゆれ、ルビの付け方、文の長さ、語の一覧）は、入れていない。
  決まりは本ごとに違うので、パッケージやプロジェクトが足すものとする。

## 原稿の側で止める

```markdown
<!-- lint-disable-next-line SSG101 -->
#### ここだけは段を飛ばす

<!-- lint-disable SSG103 -->
…この間は SSG103 を言わない…
<!-- lint-enable SSG103 -->
```

- 識別子を書かなければ、すべてのルールについて言ったことになる。識別子は、空白かカンマで区切って並べられる。
- ファイル全体については、メタデータの欄に `lintDisable: [SSG101, SSG102]` と書く。
- コメントは、構文木から拾う。コードの囲みの中に書いた同じ文字は、コメントではないので効かない。

## 採らなかった案

- **設定のファイル（`.lintrc` のようなもの）**: ルールも重さも、ほかの組み立てと同じ場所（`Program.cs`）で言えば足りる。
  読む場所を増やさない。
- **重さをルールが決める**: 同じルールの重さは、本によって変わる。並べる側に置いた。
- **正規表現だけで原稿を見る**: 行は指せるが、コードの囲みの中と外を区別できない。サイトが読むのと同じ構文木を見る。

## まだ無いもの

- `.md.razor`・Razor のページ・スタイルシート・本の設定を見るルール。今は Markdown のファイルだけ。
- 向き先（`epub`・`print`）ごとの重さ。フォントに無い文字、書店が受け付けないスタイルの検査。
- 自動の修正。SARIF や、ビルドのサーバーの注釈の形式での出力。外の文章用の道具への橋渡し。
