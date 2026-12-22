"""Generate both offline previews from the Workshop BBCode."""
import argparse
import json
from html import escape
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
folder = root / 'workshop'
title = 'Sentry’s Hose Conveyer'
labels = ['Launch banner', 'Compact', 'Industrial', 'Heavy', 'Port guide']
sections = iter(['lore', 'catalog', 'using', 'credits'])
source = (folder / 'description.bbcode.txt').read_text(encoding='utf8')
template = (folder / 'art/preview-template.html').read_text(encoding='utf8')
media = sorted((folder / 'media').glob('*.jpg'))
gallery = json.loads((folder / 'gallery.json').read_text())
if [p.name for p in media] != list(gallery) or list(gallery.values()) != re.findall(r'\[img\](.*?)\[/img\]', source):
    raise SystemExit('Check Steam gallery URLs and image order against workshop/gallery.json')
if '[b]Only run scripts from sources you trust.[/b]' not in source or '-loadScripts' not in source:
    raise SystemExit('Missing Workshop script warning')
if media[0].read_bytes() != (root / "mods/Sentry's Hose Conveyer/thumb.jpg").read_bytes():
    raise SystemExit('Update the project thumbnail from the launch banner')

buttons = []
article = ['<section id="description"><h2>Description</h2>']
markdown = ['# ' + title, '']
for path, label in zip(media, labels, strict=True):
    selected = str(not buttons).lower()
    buttons.append(f'<button type="button" aria-pressed="{selected}" aria-controls="gallery-feature" data-alt="{title} — {label}">'
                   f'<img src="media/{path.name}" alt="" width="1600" height="900"><span>{label}</span></button>')
    source = source.replace(gallery[path.name], 'media/' + path.name)

def inline(text, html):
    if html:
        text = escape(text)
    for tag, element, mark in [('b', 'strong', '**'), ('i', 'em', '*')]:
        text = text.replace(f'[{tag}]', f'<{element}>' if html else mark)
        text = text.replace(f'[/{tag}]', f'</{element}>' if html else mark)
    return re.sub(r'\[url=(https://[^\]]+)\](.*?)\[/url\]', r'<a href="\1">\2</a>' if html else r'[\2](\1)', text)

for line in source.splitlines():
    if line in ('[list]', '[/list]'):
        article.append('<ul>' if line == '[list]' else '</ul>')
    elif line.startswith('[img]'):
        src = line[5:-6]
        alt = title + ' — ' + labels[media.index(folder / src)]
        article.append(f'<img src="{src}" alt="{alt}" loading="lazy">')
        markdown.append(f'![{alt}]({src})')
    elif line.startswith(('[h2]', '[h3]')):
        depth = int(line[2])
        if depth == 2:
            article.append(f'</section><section id="{next(sections)}">')
        heading = line[4:-5]
        article.append(f'<h{depth}>{escape(heading)}</h{depth}>')
        markdown.append('#' * depth + ' ' + heading)
    elif line:
        item = line.startswith('[*]')
        tag = 'li' if item else 'p'
        text = line.removeprefix('[*]')
        article.append(f'<{tag}>{inline(text, True)}</{tag}>')
        markdown.append(('- ' if item else '') + inline(text, False))
    else:
        markdown.append('')
article.append('</section>')
page = template.replace('@GALLERY@', '\n'.join(buttons)).replace('@ARTICLE@', '\n'.join(article))
parser = argparse.ArgumentParser()
parser.add_argument('--check', action='store_true')
args = parser.parse_args()
for name, data in [('preview.html', page), ('page-preview.md', '\n'.join(markdown) + '\n')]:
    path = folder / name
    if args.check:
        if not path.exists() or path.read_text(encoding='utf8') != data:
            raise SystemExit(f'Run python Tools/workshop.py to refresh {name}')
    else:
        path.write_text(data, encoding='utf8')
print('Workshop previews and thumbnail match the five gallery images.')
