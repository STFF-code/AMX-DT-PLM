# -*- coding: utf-8 -*-
"""
check_cs.py —— C# 源码的轻量结构检查（没有 Unity 也能用）

做两件事：
  1. 剥掉字符串/字符/注释，再检查 () [] {} 是否配对、是否错配 —— 能抓住
     "少一个右括号""多一个花括号"这类编译期最常见的结构错误。
  2. 统计关键符号（class/interface/方法数）与编码问题（BOM、异常字符）。

用法：
    python check_cs.py 文件1.cs [文件2.cs ...]
    python check_cs.py 目录           （扫描目录下所有 .cs）

它不替代编译器，只用来在"改完立刻自检"，比打开 Unity 等重编译快得多。
"""
import io
import os
import sys


def strip_code(src):
    """把字符串/字符/注释替换成空格（保留换行），返回纯符号序列。"""
    out = []
    i, n = 0, len(src)
    state = None
    while i < n:
        c = src[i]
        nx = src[i + 1] if i + 1 < n else ""
        if state is None:
            if c == "/" and nx == "/":
                state = "line"; i += 2; continue
            if c == "/" and nx == "*":
                state = "block"; i += 2; continue
            if c == "@" and nx == '"':
                state = "verbatim"; i += 2; continue
            if c == '"':
                state = "str"; out.append(" "); i += 1; continue
            if c == "'":
                state = "char"; out.append(" "); i += 1; continue
            out.append(c); i += 1; continue
        if state == "line":
            if c == "\n":
                state = None; out.append("\n")
            i += 1; continue
        if state == "block":
            if c == "*" and nx == "/":
                state = None; i += 2; continue
            if c == "\n":
                out.append("\n")
            i += 1; continue
        if state == "str":
            if c == "\\":
                i += 2; continue
            if c == '"':
                state = None
            i += 1; continue
        if state == "char":
            if c == "\\":
                i += 2; continue
            if c == "'":
                state = None
            i += 1; continue
        if state == "verbatim":
            if c == '"' and nx == '"':
                i += 2; continue
            if c == '"':
                state = None
            if c == "\n":
                out.append("\n")
            i += 1; continue
    return "".join(out)


def check(path):
    raw = io.open(path, "rb").read()
    if raw.startswith(b"\xef\xbb\xbf"):
        return False, "带 UTF-8 BOM（Unity 能读，但建议去掉）", None
    src = raw.decode("utf-8", errors="replace")
    code = strip_code(src)
    stack = []
    line = 1
    for ch in code:
        if ch == "\n":
            line += 1
        elif ch in "([{":
            stack.append((ch, line))
        elif ch in ")]}":
            if not stack:
                return False, "第 %d 行出现多余的 %s" % (line, ch), None
            o, ol = stack.pop()
            want = {"(": ")", "[": "]", "{": "}"}[o]
            if ch != want:
                return False, "第 %d 行的 %s 与第 %d 行的 %s 不匹配" % (line, ch, ol, o), None
    if stack:
        o, ol = stack[-1]
        return False, "第 %d 行的 %s 没有闭合" % (ol, o), None
    info = dict(classes=code.count(" class "), interfaces=code.count(" interface "),
                methods=code.count("(") - code.count("new ") - code.count("if (") * 0,
                lines=src.count("\n") + 1)
    return True, "结构 OK", info


def main():
    targets = []
    for a in sys.argv[1:]:
        if os.path.isdir(a):
            for r, _, fs in os.walk(a):
                for f in fs:
                    if f.endswith(".cs"):
                        targets.append(os.path.join(r, f))
        else:
            targets.append(a)
    if not targets:
        print("用法: python check_cs.py 文件或目录 ...")
        return
    bad = 0
    for p in targets:
        ok, msg, info = check(p)
        print("%-30s %s" % (os.path.basename(p), msg))
        if not ok:
            bad += 1
    print("\n共 %d 个文件，%d 个有问题" % (len(targets), bad))
    return 0 if bad == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
