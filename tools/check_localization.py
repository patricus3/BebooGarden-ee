#!/usr/bin/env python3
"""Checks that every language the game ships is complete.

The game speaks from BebooText.resx (English) and one file per language. A key that
only exists in English is not a build error, which is exactly how the touch welcome
and the touch quick tips went missing for every language but English: on a phone a
Polish player heard the keyboard instructions instead. So this fails the build when a
language is missing a key, has an empty one, or drops a {0} placeholder, and warns
about a value that is still the English text.

Run: python3 tools/check_localization.py
"""
import glob
import os
import re
import sys

CONTENT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'BebooGarden.Core', 'Content')
BASE = 'BebooText.resx'
ENTRY = re.compile(r'<data name="([^"]+)"[^>]*>\s*<value>(.*?)</value>', re.S)
PLACEHOLDER = re.compile(r'\{\d+\}')

def read(path):
    with open(path, encoding='utf-8-sig') as handle:
        return dict(ENTRY.findall(handle.read()))

def main():
    base_path = os.path.join(CONTENT, BASE)
    if not os.path.isfile(base_path):
        print('no %s in %s' % (BASE, CONTENT))
        return 1
    base = read(base_path)

    problems = []
    warnings = []
    languages = sorted(glob.glob(os.path.join(CONTENT, 'BebooText.*.resx')))
    if not languages:
        print('no translated files found')
        return 1

    for path in languages:
        name = os.path.basename(path)[len('BebooText.'):-len('.resx')]
        text = read(path)

        for key in sorted(base):
            if key not in text:
                problems.append('%s: missing "%s"' % (name, key))
                continue
            value = text[key].strip()
            if not value:
                problems.append('%s: empty "%s"' % (name, key))
                continue
            # The same set of placeholders, in any order and repeated if the sentence wants the
            # name twice: a translation may say the beboo's name more often than the English does,
            # but it may not drop it, and it may never invent {1} when only {0} is passed.
            want = sorted(set(PLACEHOLDER.findall(base[key])))
            got = sorted(set(PLACEHOLDER.findall(value)))
            if want != got:
                problems.append('%s: "%s" has placeholders %s, English has %s' % (name, key, got or 'none', want or 'none'))
            elif len(value) > 25 and value == base[key].strip():
                warnings.append('%s: "%s" is still the English text' % (name, key))

        for key in sorted(set(text) - set(base)):
            problems.append('%s: "%s" is not in %s' % (name, key, BASE))

        print('%-10s %3d strings, checked against %d' % (name, len(text), len(base)))

    for line in warnings:
        print('warning: ' + line)
    for line in problems:
        print('error: ' + line)

    if problems:
        print('%d problem(s) in %d language(s)' % (len(problems), len(languages)))
        return 1
    print('every language is complete')
    return 0

if __name__ == '__main__':
    sys.exit(main())
