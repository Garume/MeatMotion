"""Syntax highlighting for code blocks, done once at build time."""
from html import escape

from pygments import format as render
from pygments.formatters import HtmlFormatter
from pygments.lexers import get_lexer_by_name
from pygments.token import Name, Text, Whitespace
from pygments.util import ClassNotFound

ALIASES = {"cs": "csharp", "c#": "csharp", "ps1": "powershell", "pwsh": "powershell"}
_formatter = HtmlFormatter(nowrap=True)


def code_html(code, lang="csharp"):
    """Return the inner HTML of a <code> element, highlighted when the language is known."""
    lang = ALIASES.get(lang.lower(), lang.lower())
    try:
        lexer = get_lexer_by_name(lang)
    except ClassNotFound:
        return escape(code)
    tokens = list(lexer.get_tokens(code))
    if lang == "csharp":
        tokens = _classify_names(tokens)
    return render(tokens, _formatter).rstrip("\n")


def _visible(tokens):
    return [(i, v) for i, (k, v) in enumerate(tokens) if k not in (Text, Whitespace) and v.strip()]


def _classify_names(tokens):
    """The C# lexer reports most identifiers as plain names: mark calls and type-like names."""
    visible = _visible(tokens)
    order = {index: n for n, (index, _) in enumerate(visible)}
    result = []
    for i, (kind, value) in enumerate(tokens):
        if kind is Name and i in order:
            n = order[i]
            following = visible[n + 1][1] if n + 1 < len(visible) else ""
            previous = visible[n - 1][1] if n > 0 else ""
            if following.startswith("("):
                kind = Name.Function
            elif value[:1].isupper() and not previous.endswith("."):
                kind = Name.Class
        result.append((kind, value))
    return result
