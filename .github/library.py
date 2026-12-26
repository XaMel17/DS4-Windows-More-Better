import base64
import binascii
import hashlib
import json
import os
import re
import time
import unicodedata
import urllib.error
import urllib.parse
import urllib.request
import zlib

LIST = "docs/library/list.json"
PARTS = ("Game", "Name", "What it does", "Keyboard", "Code")
YES = {"ok", "okay", "oui", "yes"}
OUT = {"remove", "delete", "retire", "supprime"}
MOST_CODE, MOST_TEXT = 60000, 1000000


class Refused(Exception):
    pass


def tidy(text, most, lines=False):
    text = text.replace("\r\n", "\n")
    if not lines:
        text = " ".join(text.split())
    text = "".join(c for c in text if c == "\n" or unicodedata.category(c) not in ("Cc", "Cf", "Co", "Cn", "Cs"))
    return re.sub(r"\n{3,}", "\n\n", text).strip()[:most].strip()


def parts_of(body):
    found = {}
    titles = "|".join(re.escape(p) for p in PARTS)
    pieces = re.split(r"(?m)^### (" + titles + r")[ \t]*$", (body or "").replace("\r\n", "\n"))
    for title, text in zip(pieces[1::2], pieces[2::2]):
        found.setdefault(title, text.strip())
    missing = [p for p in PARTS if not found.get(p)]
    if missing:
        raise Refused("The request has no part called " + ", ".join(missing) + ".")
    return found


def open_code(text):
    code = re.search(r"MB1-[A-Za-z0-9+/]+", re.sub(r"\s", "", text))
    if not code:
        raise Refused("There is no profile code in the request.")
    code = code.group()
    if len(code) > MOST_CODE:
        raise Refused("The code is too long.")
    damaged = Refused("The code is not complete: it must be copied again.")
    try:
        data = base64.b64decode(code[4:] + "=" * (-(len(code) - 4) % 4))
        if len(data) < 8 or len(data) != 3 + int.from_bytes(data[:3], "big"):
            raise damaged
        unpack = zlib.decompressobj(-15)
        plain = unpack.decompress(data[7:], MOST_TEXT)
        if unpack.unconsumed_tail or not unpack.eof or zlib.crc32(b"\0" + plain) != int.from_bytes(data[3:7], "little"):
            raise damaged
        profile = json.loads(plain.decode("utf-8"))
    except (binascii.Error, zlib.error, ValueError):
        raise damaged
    if not isinstance(profile, dict) or not isinstance(profile.get("Rules"), list):
        raise Refused("The code is not one of a profile.")
    if profile.get("Program") or any(isinstance(r, dict) and str(r.get("Action")).lower() == "run" for r in profile["Rules"]):
        raise Refused("This profile starts a program: it can't be in the library.")
    return code, len(profile["Rules"])


def entry_of(issue):
    part = parts_of(issue["body"])
    code, rules = open_code(part["Code"])
    entry = {
        "id": str(issue["number"]),
        "game": tidy(part["Game"], 60),
        "name": tidy(part["Name"], 40),
        "about": tidy(part["What it does"], 400, True),
        "by": issue["user"]["login"],
    }
    if not entry["game"] or not entry["name"] or not entry["about"]:
        raise Refused("The game, the name or the text is empty.")
    keys = tidy(part["Keyboard"], 200)
    if re.fullmatch(r"[0-9A-F]{96}", keys):
        entry["keys"] = keys
    entry["code"] = code
    return entry, rules


def changed(text, issue, word):
    book = json.loads(text)
    number = str(issue["number"])
    others = [p for p in book["profiles"] if p["id"] != number]
    if word in OUT:
        if len(others) == len(book["profiles"]):
            raise Refused("This profile is not in the library.")
        book["profiles"] = others
        said = "Taken out of the library."
    else:
        entry, rules = entry_of(issue)
        same = [p for p in others if p["code"] == entry["code"]]
        if same:
            raise Refused("The same profile is already in the library.")
        book["profiles"] = others + [entry]
        shown = "\n".join((entry["game"] + ", " + entry["name"], entry["about"])).replace("```", "'''")
        said = "In the library now, thank you. The tool shows it after a few minutes.\n\n```text\n" + shown + "\n\nRules: " + str(rules) + "\n```\n"
    return json.dumps(book, ensure_ascii=False, indent=1) + "\n", said


class GitHub:
    def __init__(self, where, token):
        self.where, self.token = where, token

    def ask(self, method, path, data=None, raw=False):
        request = urllib.request.Request(self.where + path, method=method, data=None if data is None else json.dumps(data).encode())
        request.add_header("Authorization", "Bearer " + self.token)
        request.add_header("Accept", "application/vnd.github.raw+json" if raw else "application/vnd.github+json")
        request.add_header("Content-Type", "application/json")
        with urllib.request.urlopen(request, timeout=30) as answer:
            return answer.read()


def answer(event, github, wait=time.sleep):
    issue, comment = event["issue"], event["comment"]
    owner = event["repository"]["owner"]["login"]
    word = re.match(r"\W*(\w*)", comment["body"] or "").group(1).lower()
    if comment["user"]["login"] != owner or "pull_request" in issue or not issue["title"].startswith("Library:") or word not in YES | OUT:
        return "nothing to do"
    place = "/contents/" + urllib.parse.quote(LIST)
    here = "/issues/" + str(issue["number"])
    try:
        for turn in range(6):
            old = github.ask("GET", place, raw=True)
            text, said = changed(old.decode("utf-8"), issue, word)
            me = {"name": owner, "email": str(comment["user"]["id"]) + "+" + owner + "@users.noreply.github.com"}
            commit = {
                "message": ("Library: remove " if word in OUT else "Library: add ") + "request " + str(issue["number"]),
                "content": base64.b64encode(text.encode()).decode(),
                "sha": hashlib.sha1(b"blob %d\0" % len(old) + old).hexdigest(),
                "author": me,
                "committer": me,
            }
            try:
                github.ask("PUT", place, commit)
                break
            except urllib.error.HTTPError as e:
                # Another answer changed the list at the same time.
                if e.code not in (409, 422) or turn == 5:
                    raise
                wait(1 + turn)
    except Refused as e:
        github.ask("POST", here + "/comments", {"body": "Not done: " + str(e)})
        return "refused"
    github.ask("POST", here + "/comments", {"body": said})
    github.ask("PATCH", here, {"state": "closed", "state_reason": "not_planned" if word in OUT else "completed"})
    return "removed" if word in OUT else "added"


if __name__ == "__main__":
    with open(os.environ["GITHUB_EVENT_PATH"], encoding="utf-8") as f:
        event = json.load(f)
    print(answer(event, GitHub(os.environ.get("GITHUB_API_URL", "https://api.github.com") + "/repos/" + os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_TOKEN"])))
