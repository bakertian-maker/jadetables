"""Builds Resources/SharedResource.<culture>.resx from translations.<culture>.py.

For each language, checks that every L["..."] key used in Components/ and Localization/ has a
translation, and warns about translations no longer used. Run from anywhere:
    python GameWeb/Resources/build_resx.py
"""
import glob
import importlib.util
import os
import re
import sys
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)

# culture -> (translations file, dictionary name)
LANGUAGES = {
    "zh-Hans": ("translations.zh-Hans.py", "ZH_HANS"),
    "zh-Hant": ("translations.zh-Hant.py", "ZH_HANT"),
}

# Keys used through variables rather than literals (catalog entries, wind names).
DYNAMIC_KEYS = [
    "Three Kingdoms",
    "Buy cities, build capitals, collect tolls.",
    "Choose Cao Cao, Liu Bei, Sun Quan or another lord, roll the dice round ancient China and buy its famous cities. Play your stratagems, and become the richest lord in the realm.",
    "Ambush from Ten Sides",
    "Six Campaigns to Mount Qi",
    "Angering Zhou Yu Three Times",
    "Eight Tigers March West",
    "Erlang Carries the Mountains",
    "Stop the Chariot, Ask the Way",
    "Five Soldiers Capture the King",
    "Seven Kingdoms Seek Talent",
    "Golden Man and Seven Swallows",
    "Single Cannon, Six Sorties",
    "Low Horse, Six Sorties",
    "Two Cannons Race Ahead",
    "Eight Immortals Cross the Sea",
    "Seven Sages Through the Pass",
    "The Jade Returned to Zhao",
    "Twelve Railings",
    "Four Bandits Capture the King",
    "Young Friends Watch the Lanterns",
    "The published solution ends in a draw.",
    "The published solution wins for Red.",
    "The four most famous",
    "Hold the draw",
    "Find the win",
    "Seven Stars Gathering",
    "Wild Horse Ploughs the Field",
    "Earthworms Tame the Dragon",
    "A Thousand Miles Alone",
    "Each side has seven pieces, which gives it its name. It is often called the king of endgames: Red looks close to winning, but one careless move loses.",
    "Two chariots and a horse seem to have a forced checkmate. Black has a hidden answer, and a long fight follows. This is the 1801 board; later books took away the soldiers at the edges.",
    "Red's two chariots are the dragon, and Black's humble soldiers are the earthworms that tie them down.",
    "Red's only chariot has to hold back a horse and four soldiers on its own.",
    "The old books call it a draw.",
    "The old book calls it a draw. Some later analysts think Black can win.",
    "The server is busy right now. Please try again in a few minutes.",
    "The site is about to update. Please start your game in a few minutes.",
    "The site will update soon. You can finish your game; new games start again afterwards.",
    "Hong Kong Mahjong", "Four players, 136 tiles, one winning hand.",
    "Classic Cantonese rules with faan scoring. Play the computer straight away, or open a private room and send the link to three friends.",
    "Daily Xiangqi Puzzle", "Three new checkmate puzzles a day.",
    "Find the checks that force checkmate, however Black replies. Easy, medium and hard, with a daily streak.",
    "4 players", "Xiangqi", "Chinese chess on the river board.",
    "Two generals, one river. Play a friend or the computer, from beginner level up.", "2 players",
    "Dou Dizhu", "Fight the landlord.", "Three players, one landlord. Bid, team up and empty your hand first.", "3 players",
    "Taiwanese Mahjong", "Taiwanese", "Sixteen tiles, flowers and dealer streaks.",
    "Riichi Mahjong", "Riichi", "Japanese mahjong: riichi, dora and yaku.",
    "The mahjong played in Japan and in most online games. Declare riichi, collect dora and score with yaku, against the computer at three levels or with friends.",
    "Five sets and a pair instead of four. Flowers count, any finished hand wins, and the stakes grow while the dealer holds on.",
    "Sichuan Mahjong", "Sichuan", "Blood battle: play on until three players win.",
    "108 tiles, no chows and a suit you must throw away. A win doesn't end the hand, so everyone keeps playing for points.",
    "Guandan", "Two teams, two packs, wild hearts.",
    "Big Two", "Thirteen cards each, and the 2s are top.",
    "Tiến lên", "Vietnam's race to empty your hand.",
    "Tractor", "Two teams, trumps, and the race to A.",
    "Run Fast", "Three players, 16 cards, must beat if you can.",
    "The quick three-player race from southern China: straights, three with two, planes and bombs that score. You may only pass when nothing beats it.",
    "Also called 升级 or 80 Points: declare trumps, win tricks with pairs and tractors, collect the 5s, 10s and kings, and climb the levels.",
    "Straights of any length, runs of pairs, and bombs that chop the 2s. Sit out once you pass, and don't get frozen.",
    "Chinese Poker", "Thirteen cards, three hands, one showdown.",
    "Split 13 cards into three poker hands, each at least as strong as the one in front. Then everyone compares, row by row.",
    "Gomoku", "Five in a row wins.",
    "Go", "Surround more of the board.",
    "The ancient game of stones and territory, on 9×9, 13×13 or 19×19. Capture by surrounding, then count who holds more of the board.",
    "Chinese Checkers", "2–6 players", "Hop across the star and get home first.",
    "A race for two to six players. Step or jump your ten marbles across the star and fill the point on the far side.",
    "Jungle Chess", "Lions leap, rats swim, elephants beware.",
    "Eight animals a side on a board with a river, traps and dens. Outrank your opponent, or slip into their den.",
    "Chinese Dark Chess", "Dark Chess", "Flip, chase and capture on half a board.",
    "All 32 Xiangqi pieces start face down. Turn them over, find out which side is yours and capture every enemy piece.",
    "Mahjong Solitaire", "Solitaire", "Match free tiles in a stacked turtle.", "1 player",
    "Mahjong & Tile", "Board & Strategy", "Card Games",
    "Take turns placing black and white stones: the first to line up five wins. Quick to learn, with a computer opponent from beginner to strong.",
    "Four players, each for themselves: beat every play with a bigger one and empty your hand first. Play friends or the computer.",
    "Four players in two teams race to go out first and climb from 2 to A. Play with three friends, or the computer fills the seats.",
    "Junqi", "Army chess with hidden pieces.",
    "Four-player Junqi", "Two teams of partners on a cross-shaped board.",
    "Four armies, hidden pieces and railways round the whole board. Team up with the player opposite and take both enemy flags.",
    "Arrange your army in secret, then attack. Only the referee sees both sides: capture the enemy flag to win.",
    "East", "South", "West", "North",
    # Xiangqi piece names (XqText.PieceName)
    "General", "Advisor", "Elephant", "Horse", "Chariot", "Cannon", "Soldier",
    # Card suits (DdzText.CardName)
    "Spades", "Hearts", "Clubs", "Diamonds",
    # Account emails (Accounts/AccountEmails.cs passes these keys as arguments)
    "Confirm your Jade Tables account", "Hello {0}, thanks for joining Jade Tables. Please confirm your email address:",
    "Confirm my email", "If you didn't create an account, you can ignore this email.",
    "Reset your Jade Tables password",
    "Hello {0}, someone (hopefully you) asked to reset the password for your Jade Tables account:",
    "If you didn't ask for this, you can ignore this email; your password stays the same. The link works for one day.",
]

out = sys.stdout.buffer


def say(text):
    out.write((text + "\n").encode("utf-8"))


def used_keys():
    pattern = re.compile(r'\b[Ll]\["((?:[^"\\]|\\.)*)"')
    keys = []
    files = glob.glob(os.path.join(PROJECT, "Components", "**", "*.razor"), recursive=True)
    files += glob.glob(os.path.join(PROJECT, "Localization", "*.cs"))
    files += glob.glob(os.path.join(PROJECT, "Accounts", "*.cs"))
    for f in files:
        text = open(f, encoding="utf-8-sig").read()
        for m in pattern.finditer(text):
            key = m.group(1).replace('\\"', '"')
            if key not in keys:
                keys.append(key)
    for key in DYNAMIC_KEYS:
        if key not in keys:
            keys.append(key)
    return keys


def load(file_name, var):
    spec = importlib.util.spec_from_file_location(var.lower(), os.path.join(HERE, file_name))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return getattr(module, var)


HEADER = '''<?xml version="1.0" encoding="utf-8"?>
<!-- Generated by build_resx.py from {source}. Edit that file, not this one. -->
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
'''

keys = used_keys()
failed = False
for culture, (file_name, var) in LANGUAGES.items():
    table = load(file_name, var)
    missing = [k for k in keys if k not in table]
    unused = [k for k in table if k not in keys]
    if missing:
        say("%s: missing translations:\n%s" % (culture, "\n".join("  " + k for k in missing)))
        failed = True
        continue
    # .NET ignores a name that differs from an earlier one only in capitals.
    seen = {}
    clashes = [(seen[k.lower()], k) for k in table if seen.setdefault(k.lower(), k) != k]
    if clashes:
        say("%s: names that differ only in capitals:\n%s" % (culture, "\n".join("  %s / %s" % c for c in clashes)))
        failed = True
        continue
    if unused:
        say("%s: unused translations (kept):\n%s" % (culture, "\n".join("  " + k for k in unused)))
    lines = [HEADER.format(source=file_name)]
    for key in sorted(table):
        lines.append('  <data name="%s" xml:space="preserve"><value>%s</value></data>\n'
                     % (escape(key, {'"': "&quot;"}), escape(table[key])))
    lines.append("</root>\n")
    target = os.path.join(HERE, "SharedResource.%s.resx" % culture)
    with open(target, "w", encoding="utf-8", newline="\n") as f:
        f.writelines(lines)
    say("%s: wrote %d strings to %s" % (culture, len(table), target))

sys.exit(1 if failed else 0)
