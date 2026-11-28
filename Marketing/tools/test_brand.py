import brand


def test_logo_is_transparent_and_exact_width():
    im = brand.render_logo(1280)
    assert im.mode == "RGBA" and im.width == 1280
    assert im.getpixel((0, 0))[3] == 0 and im.getpixel((im.width - 1, im.height - 1))[3] == 0
    # the letters are there: some fully opaque green pixels
    px = im.resize((320, im.height * 320 // 1280)).getdata()
    assert any(a > 250 and g > 200 for (r, g, b, a) in px)


def test_logo_fits_box():
    im = brand.render_logo(1280, max_h=300)
    assert im.width <= 1280 and im.height <= 300 and (im.width == 1280 or im.height == 300)


def test_card_is_full_frame_rgba():
    im = brand.render_card("Now hiring: night shift.", small="Afterlife Necromancer Industries")
    assert im.size == (1920, 1080) and im.mode == "RGBA"
    assert im.getpixel((5, 5))[3] < 255  # see-through edges, so footage shows behind


def test_card_text_wraps_inside_safe_area():
    im = brand.render_card("A very long line of corporate nonsense that must wrap before it leaves the safe area of the frame")
    bbox = im.getchannel("A").point(lambda a: 255 if a > 200 else 0).getbbox()
    assert bbox[0] >= 96 and bbox[2] <= 1920 - 96  # 5% title-safe margin
