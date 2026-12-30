# Sentences

짧은 문장으로 이루어진 언어의 글을 낱말로 나누어 읽고, 잘못된 자리를 알리는 모듈이다.

## 목차

- 소개
- 구성과 역할
- 낱말
- 언어 만들기
- 제약
- 상세 문서

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 글을 낱말과 기호로 나누고, 문장을 하나씩 읽는 기반 클래스를 제공한다. |
| 목적 | UniEngine의 언어들이 같은 표기를 쓰게 하고, 언어마다 글을 읽는 코드를 되풀이하지 않게 한다. |
| 구현 | 언어마다 다른 낱말과 예외는 SentenceLanguage로 받고, 문장의 뜻은 SentenceReader를 상속한 쪽이 정한다. |

## 구성과 역할

| 타입 | 책임 |
| --- | --- |
| SentenceLanguage | 언어의 낱말, 이름으로 쓸 수 없는 이름, 잘못을 알릴 예외를 만드는 방법을 가진다. |
| SentenceToken | 낱말이나 기호 하나와 그 자리이다. 줄과 칸은 1부터 센다. |
| SentenceReader | 낱말을 차례로 내어 준다. 기대한 낱말이 아니면 그 자리의 예외를 던진다. 문장의 일부를 다른 객체가 읽도록 자신을 넘길 수 있다. |
| SentenceNumber | 숫자를 문장의 표기로 쓴다. 다시 읽으면 똑같은 값이 된다. |
| SentenceException | 처음 찾은 잘못 하나의 줄과 칸, 이유를 알린다. 글이 아니라 도구가 만든 문장이면 줄과 칸은 0이고 이유만 적는다. 언어마다 상속하여 자기 예외를 만든다. |

이름이 무엇을 가리키는지는 언어가 정한다. 글 하나에서만 통하는 이름도 있고 편집기가 열린 동안 이어지는 이름도 있으므로, 이 모듈은 이름의 표를 갖지 않는다.

## 낱말

| 종류 | 표기 |
| --- | --- |
| Keyword | 언어가 정한 대문자 낱말. 이름으로 쓸 수 없다. |
| Name | 글자, 숫자, 밑줄로 된 낱말. 숫자로 시작할 수 없고, 대문자가 아닌 글자가 하나는 있어야 한다. |
| Number | 숫자와 소수점. 음수는 앞에 `-`를 붙인다. 지수 표기는 읽지 않는다. |
| Text | 작은따옴표로 감싼 글. 같은 줄에서 닫는다. 글에 작은따옴표를 넣을 때는 `''`처럼 두 번 적는다. |
| Quote | 큰따옴표로 감싼 글. 같은 줄에서 닫는다. 언어가 Text와 구분할 값을 적을 때 쓴다. |
| Symbol | `( ) [ ] , . %`와 비교 기호 |

`--`부터 줄 끝까지는 주석이다. 줄바꿈은 빈칸과 같으므로 문장을 여러 줄로 나누어 쓸 수 있고, 다음 문장이 시작하는 낱말에서 문장이 끝난다.

대문자로만 된 낱말이 언어의 낱말이 아니면 오류이다. 잘못 쓴 낱말을 이름으로 읽지 않기 위해서이다.

## 언어 만들기

```csharp
internal class NoteReader : SentenceReader
{
    private static readonly SentenceLanguage _language = new(
        new[] { "NOTE", "AT" }, new[] { "nobody" },
        (message, line, column) => new NoteException(message, line, column));

    public NoteReader(string text) : base(text, _language) => ReadSentences();

    // NOTE name AT 3
    protected override void ReadSentence()
    {
        Take("NOTE");
        var name = TakeNewName();
        Take("AT");
        Add(name.Value, TakeNumber());
    }
}
```

문장이 하는 일이 읽는 동안 끝나지 않는 언어는 문장을 객체로 만들어 두었다가 실행한다. 이때 객체가 SentenceToken을 함께 가지면 실행하다 찾은 잘못도 글의 자리로 알릴 수 있다.

## 제약

- 언어의 낱말은 대문자와 소문자를 구별한다.
- 숫자 말고는 읽은 글을 다시 쓰는 기능이 없다. 언어가 자기 문장의 표기를 만든다.
- SentenceReader 하나는 글 하나를 한 번 읽는다.

## 상세 문서

| 문서 | 내용 |
| --- | --- |
| [구현](Implementation.md) | 읽는 과정과 설계 기준, 언어를 만들 때 지킬 점 |
