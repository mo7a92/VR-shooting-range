"""0.5.0 weapon finish pass (owner: "better weapon textures, the metals should be shiny").

The downloaded weapon texture sets painted their metal parts almost black (linear albedo 0.01-0.15 where the mask says
metallic) with mid smoothness, so the steel read as dull plastic: a metal's albedo IS its reflectance, and gun steel
reflects ~25-45 %. This pass, per texture set:
  * metal (mask R) albedo: luminance re-mapped into a per-finish reflectance range (rank-preserving, so wear and edge
    highlights stay brighter than the recesses), hue kept but pulled slightly towards a neutral steel tint;
  * metal smoothness (mask A): re-mapped into a polished range (worn edges smoothest);
  * non-metal (wood, polymer, fabric): untouched except a small smoothness lift on polymer.
The originals are kept once in Tools/AssetGen/weapon_tex_src/ and every run starts from them (idempotent).
Run: python Tools/AssetGen/enhance_weapon_textures.py
"""
import os
import shutil

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Art", "Weapons", "Models")
SRC = os.path.join(HERE, "weapon_tex_src")

# texture set -> (metal reflectance range (linear luminance), metal smoothness range, polymer smoothness lift, steel tint)
SETS = {
    "pistol/pistol": ((0.12, 0.32), (0.66, 0.92), 0.04, (0.96, 0.98, 1.0)),          # blued P38 slide and frame, wood grips
    "rifle/rifle": ((0.08, 0.22), (0.52, 0.82), 0.06, (0.97, 0.98, 1.0)),            # black anodised aluminium / phosphated steel
    "smg/smg": ((0.1, 0.26), (0.58, 0.86), 0.05, (0.97, 0.98, 1.0)),               # stamped, parkerised steel
    "akm/akm_decor": ((0.09, 0.26), (0.62, 0.9), 0.03, (0.95, 0.97, 1.0)),          # blued steel, laminated wood
    "sniper/sniper": ((0.1, 0.28), (0.64, 0.92), 0.03, (0.95, 0.97, 1.0)),          # blued barrel and receiver, wooden stock
    "sniper/sniper_acc": ((0.1, 0.26), (0.6, 0.9), 0.04, (0.96, 0.98, 1.0)),        # scope tube and mounts
}


def srgb_to_lin(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin_to_srgb(c):
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def find(base, suffix):
    for ext in (".png", ".jpg"):
        p = base + suffix + ext
        if os.path.exists(p):
            return p
    return None


def keep_source(path):
    os.makedirs(SRC, exist_ok=True)
    rel = os.path.relpath(path, MODELS).replace(os.sep, "__")
    dst = os.path.join(SRC, rel)
    if not os.path.exists(dst):
        shutil.copy2(path, dst)
    return dst


def filler_mask(rgb, region):
    """Flat UV padding (one colour covering a large share of the region) is excluded from the statistics."""
    q = (np.clip(rgb, 0, 0.999) * 16).astype(np.int32)
    key = q[..., 0] * 256 + q[..., 1] * 16 + q[..., 2]
    vals, counts = np.unique(key[region], return_counts=True)
    if len(vals) == 0:
        return np.zeros(region.shape, bool)
    top = vals[np.argmax(counts)]
    if counts.max() / region.sum() < 0.2:
        return np.zeros(region.shape, bool)
    pad = region & (key == top)
    # padding is a flat light fill (white / light grey); a dominant DARK colour is the real finish (M4, Uzi): keep it
    lum = rgb @ np.array([0.2126, 0.7152, 0.0722])
    rest = region & ~pad
    if not rest.any() or np.median(lum[pad]) <= np.median(lum[rest]):
        return np.zeros(region.shape, bool)
    return pad


def gain_into(values, ref, lo, hi):
    """Multiplicative exposure: the reference (median of the real metal) lands mid-range; relative variation is kept
    (no contrast stretch, so flat finishes stay flat), soft-clipped into [lo, hi]."""
    g = (lo + hi) * 0.5 / max(1e-4, ref)
    x = values * g
    t = np.clip((x - lo) / (hi - lo), -1.0, 2.0)
    t = np.where(t > 1, 1 + (1 - np.exp(-(t - 1))) * 0.15, t)  # gentle shoulder above the range
    t = np.where(t < 0, -(1 - np.exp(t)) * 0.15, t)
    return np.clip(lo + (hi - lo) * t, 0.0, 1.0)


def shift_into(values, ref, lo, hi):
    """Additive shift of smoothness: the reference lands mid-range, variation kept, clipped."""
    return np.clip(values + ((lo + hi) * 0.5 - ref), lo - 0.05, hi)


def enhance(set_name, refl, smooth, poly_lift, tint):
    base = os.path.join(MODELS, *set_name.split("/"))
    albedo_path, mask_path = find(base, "_albedo"), find(base, "_mask")
    if albedo_path is None or mask_path is None:
        print("skip", set_name, "(missing maps)")
        return
    a_src, m_src = keep_source(albedo_path), keep_source(mask_path)
    alb_img = Image.open(a_src)
    has_alpha = alb_img.mode == "RGBA"
    alb = np.asarray(alb_img.convert("RGBA")).astype(np.float64) / 255.0
    mask = np.asarray(Image.open(m_src).convert("RGBA")).astype(np.float64) / 255.0
    if mask.shape[:2] != alb.shape[:2]:
        mask = np.asarray(Image.open(m_src).convert("RGBA").resize(alb.shape[1::-1], Image.BILINEAR)).astype(np.float64) / 255.0
    metal = np.clip((mask[..., 0] - 0.25) / 0.5, 0.0, 1.0)  # soft metal weight from the metallic channel
    is_metal = metal > 0.5
    lin = srgb_to_lin(alb[..., :3])
    lum = lin @ np.array([0.2126, 0.7152, 0.0722])
    new_lin = lin.copy()
    real = is_metal & ~filler_mask(alb[..., :3], is_metal)
    if real.sum() < 100:
        real = is_metal
    if is_metal.any():
        target = gain_into(lum, float(np.median(lum[real])), *refl)
        scale = target / np.maximum(lum, 1e-4)
        scaled = lin * scale[..., None]
        # keep the hue but pull it 35 % towards a neutral steel tint of the same luminance (oxidised browns read as steel)
        grey = target[..., None] * np.array(tint)
        steel = scaled * 0.65 + grey * 0.35
        w = metal[..., None]
        new_lin = lin * (1 - w) + steel * w
    out_alb = np.concatenate([lin_to_srgb(new_lin), alb[..., 3:4]], axis=-1)
    sm = mask[..., 3].copy()
    if is_metal.any():
        s_new = shift_into(sm, float(np.median(sm[real])), *smooth)
        sm = sm * (1 - metal) + s_new * metal
    sm = np.where(metal < 0.02, np.clip(sm + poly_lift, 0, 1), sm)
    out_mask = mask.copy(); out_mask[..., 3] = sm
    img = Image.fromarray((np.clip(out_alb, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA")
    if not has_alpha:
        img = img.convert("RGB")
    if albedo_path.endswith(".jpg"):
        img.convert("RGB").save(albedo_path, quality=95, subsampling=0)
    else:
        img.save(albedo_path)
    Image.fromarray((np.clip(out_mask, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(mask_path)
    ml = new_lin @ np.array([0.2126, 0.7152, 0.0722])
    print(f"{set_name}: metal {real.mean() * 100:4.1f} % (padding excluded)  reflectance {np.median(lum[real]):.3f} -> {np.median(ml[real]):.3f}  "
          f"smoothness {np.median(mask[..., 3][real]):.2f} -> {np.median(sm[real]):.2f}" if is_metal.any() else f"{set_name}: no metal")


if __name__ == "__main__":
    for name, (refl, smooth, lift, tint) in SETS.items():
        enhance(name, refl, smooth, lift, tint)
