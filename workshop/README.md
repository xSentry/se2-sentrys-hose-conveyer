# Sentry’s Hose Conveyer on Steam

Open [preview.html](preview.html) locally to browse the gallery or read [page-preview.md](page-preview.md). Edit [description.bbcode.txt](description.bbcode.txt), then run `python Tools/workshop.py` from the repository root. The release checks both generated previews.

The five gallery JPEGs are hosted on Steam in numeric order. The first is also the project thumbnail. When replacing images, update both gallery.json and the BBCode with their new Steam URLs. Local previews work offline. The script review link points to the exact Git commit shipped on Steam. Update it when publishing changed scripts.

To regenerate artwork, run Blender 5.2 in background mode with `--python-exit-code 1 -P workshop/art/render.py`, then `python workshop/art/compose.py` with Pillow and the Windows fonts installed. The intermediate renders live under outputs/catalog. The preview layout follows the Airlock catalog.

See [the guide](../GUIDE.md) for content and description updates. The upload payload is dist/Sentry-Hose.zip. Keep artwork sources, docs and test drivers outside the upload.
