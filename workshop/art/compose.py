"""Lay out the hose renders in the Sentry Workshop catalog style."""


from pathlib import Path
import math
import os
import random

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont, ImageOps


SIZE = (1600, 900)
AMBER = "#ffca62"
PAPER = "#f4f0e5"
MUTED = "#b5c5d4"
RULE = "#3e5265"
FONTS = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
WORKSHOP = Path(__file__).resolve().parents[1]
def display(size, weight=700, width=75):
    font = ImageFont.truetype(str(FONTS / "bahnschrift.ttf"), size)
    font.set_variation_by_axes([weight, width])
    return font


def mono(size):
    return ImageFont.truetype(str(FONTS / "consola.ttf"), size)


def label(draw, point, text, size=23, fill=MUTED, anchor="lt"):
    draw.text(point, text, font=mono(size), fill=fill, anchor=anchor)


def heading(draw, point, text, size, fill=PAPER):
    draw.text(point, text, font=display(size), fill=fill, anchor="lt")


def background():
    mask = Image.new("L", (400, 225))
    mask.putdata([
        round(255 * math.exp(-1.9 * (((x - 292) / 230) ** 2 + ((y - 113) / 149) ** 2)))
        for y in range(mask.height)
        for x in range(mask.width)
    ])
    field = ImageOps.colorize(mask.resize(SIZE, Image.Resampling.BICUBIC), "#101820", "#395570")
    rand = random.Random(127)
    grain = Image.new("L", (800, 450))
    grain.putdata([rand.randint(125, 131) for _ in range(grain.width * grain.height)])
    grain = grain.resize(SIZE, Image.Resampling.BILINEAR).convert("RGB")
    return ImageChops.add(field, grain, offset=-128).convert("RGBA")


def shield(draw, x, y):
    outline = ((0, 0), (42, 0), (42, 28), (21, 47), (0, 28))
    cutout = ((9, 9), (34, 9), (34, 16), (18, 16), (18, 20), (31, 20),
              (31, 26), (21, 35), (14, 29), (21, 25), (9, 25))
    draw.polygon([(x + dx, y + dy) for dx, dy in outline], fill=AMBER)
    draw.polygon([(x + dx, y + dy) for dx, dy in cutout], fill="#15212d")


def frame(image, upper_left, upper_right=""):
    draw = ImageDraw.Draw(image)
    shield(draw, 83, 79)
    label(draw, (145, 92), upper_left)
    if upper_right:
        label(draw, (1518, 92), upper_right, anchor="rt")
    draw.line((84, 155, 1518, 155), fill=RULE, width=2)
    draw.line((84, 768, 1518, 768), fill=RULE, width=2)
    for i in range(5):
        x = 1437 + 17 * i
        draw.polygon(((x, 830), (x + 9, 830), (x + 19, 816), (x + 10, 816)), fill=AMBER)
    return draw


def grid(image, box):
    x0, y0, x1, y1 = box
    layer = Image.new("RGBA", SIZE)
    draw = ImageDraw.Draw(layer)
    for x in range(x0, x1 + 1, 54):
        draw.line((x, y0, x, y1), fill=(178, 204, 223, 18))
    for y in range(y0, y1 + 1, 54):
        draw.line((x0, y, x1, y), fill=(178, 204, 223, 18))
    for x, y, dx, dy in ((x0, y0, 1, 1), (x1, y0, -1, 1), (x0, y1, 1, -1), (x1, y1, -1, -1)):
        draw.line((x + 19 * dx, y, x, y, x, y + 19 * dy), fill=(181, 200, 217, 115), width=2)
    image.alpha_composite(layer)


def product(image, file, center, box, angle):
    with Image.open(file) as source:
        tool = source.convert("RGBA")
    tool = tool.rotate(angle, resample=Image.Resampling.BICUBIC, expand=True)
    tool = tool.crop(tool.getbbox())
    tool.thumbnail(box, Image.Resampling.LANCZOS)
    x = round(center[0] - tool.width / 2)
    y = round(center[1] - tool.height / 2)
    shadow = Image.new("L", SIZE)
    shadow.paste(tool.getchannel("A"), (x + 12, y + 19))
    shade = Image.new("RGBA", SIZE, "#081019")
    shade.putalpha(shadow.filter(ImageFilter.GaussianBlur(24)).point(lambda opacity: opacity * 0.62))
    image.alpha_composite(shade)
    image.alpha_composite(tool, (x, y))


def save(image, file):
    file.parent.mkdir(parents=True, exist_ok=True)
    image.convert("RGB").save(file, quality=94, subsampling=0, optimize=True)



renders = WORKSHOP.parent / "outputs/catalog"
media = WORKSHOP / "media"
title = "SENTRY’S HOSE CONVEYER"

image = background()
grid(image, (730, 176, 1518, 730))
draw = frame(image, "ALMAGEST FIELD SUPPLY")
heading(draw, (82, 214), "SENTRY’S", 125)
heading(draw, (82, 341), "HOSE", 120, AMBER)
heading(draw, (82, 460), "CONVEYER", 120, AMBER)
draw.text((86, 613), "Park it where it fits.", font=display(38, 500, 94), fill=PAPER, anchor="lt")
label(draw, (84, 811), "SPACE ENGINEERS 2")
label(draw, (731, 811), "FLEXIBLE CONVEYOR CONNECTIONS")
product(image, renders / "Banner.png", (1121, 451), (740, 540), 0)
save(image, media / "01-launch-banner.jpg")


import shutil
shutil.copyfile(media/"01-launch-banner.jpg", WORKSHOP.parent/"mods/Sentry's Hose Conveyer/thumb.jpg")

for number, (name, size, reach, mate) in enumerate((
    ("Compact", "0.5 m", "25 m", "0.5 m hatch"),
    ("Industrial", "1.5 m", "150 m", "0.5 m hatch"),
    ("Heavy", "1.5 m", "150 m", "Large docking ring"),
), 2):
    image = background()
    grid(image, (651, 176, 1518, 730))
    draw = frame(image, "HOSE CATALOG", title)
    label(draw, (84, 290), "HEAVY HOSE CONNECTOR" if number == 4 else "HOSE CONNECTOR", fill=AMBER)
    heading(draw, (79, 343), name.upper(), (130,107,163)[number-2])
    draw.line((84, 505, 159, 505), fill=AMBER, width=4)
    product(image, renders / f"{name}.png", (1084, 451), (810, 526), 0)
    for x, value, caption in (
        (84, size, "REEL SIZE"),
        (496, reach, "HOSE LENGTH"),
        (888, mate, "RECEIVER"),
    ):
        heading(draw, (x, 786), value, 54)
        label(draw, (x + 2, 841), caption, 20)
    for x in (454, 846):
        draw.line((x, 792, x, 860), fill=RULE, width=2)
    save(image, media / f"{number:02d}-{name.lower()}.jpg")

image=background()
grid(image,(651,176,1518,730))
draw=frame(image,"FIELD GUIDE",title)
heading(draw,(81,270),"WHICH",114)
heading(draw,(81,388),"PORT?",114,AMBER)
for x,large in [(876,False),(1294,True)]:
    y=401
    draw.rounded_rectangle((x-127,y-127,x+127,y+127),radius=20,outline=MUTED,width=5,fill="#192833")
    for dx in (-108,108):
        for dy in (-108,108):
            draw.ellipse((x+dx-4,y+dy-4,x+dx+4,y+dy+4),fill=MUTED)
    if large:
        for radius,color,w in [(106,PAPER,5),(92,AMBER,14),(65,MUTED,3)]:
            draw.ellipse((x-radius,y-radius,x+radius,y+radius),outline=color,width=w)
        for k in range(4):
            t=math.pi*(.25+.5*k)
            draw.line([(x+math.cos(t)*r,y+math.sin(t)*r) for r in (76,109)],fill="#192833",width=15)
    else:
        draw.rounded_rectangle((x-91,y-91,x+91,y+91),radius=14,outline=AMBER,width=15)
        for side in (-1,1):
            t=x+side*25
            draw.line((t,y-64,t,y+64),fill=MUTED,width=5)
        draw.line((x,y-83,x,y+83),fill="#0b141e",width=12)
        draw.rounded_rectangle((x-18,y-12,x+18,y+12),radius=4,fill=AMBER)
    label(draw,(x,578),"LARGE DOCKING RING" if large else "0.5 M HATCH",25,PAPER,"mt")
    label(draw,(x,629),"HEAVY" if large else "COMPACT + INDUSTRIAL",24,AMBER,"mt")
label(draw,(84,811),"MATCH THE COUPLING TO THE PORT")
label(draw,(731,811),"STANDARD HOSES ALSO FIT YOUR BACKPACK")
save(image,media/"05-port-guide.jpg")
