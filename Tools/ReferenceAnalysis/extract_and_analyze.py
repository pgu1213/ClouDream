#!/usr/bin/env python3
"""
Raw Reference Frame Extractor & Quantitative Metric Analyzer for ClouDream.
Extracts frames from the reference MP4 video and computes exact CIELAB/sRGB/Linear
palettes, silhouette edge sharpness, multi-scale lobe frequency spectrum,
multi-strata coverage, and video motion/parallax/stability metrics.
"""

import json
import math
import os
import sys
from pathlib import Path
import cv2
import numpy as np


REF_IMG_1 = Path(r"C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/.user_uploaded/media_1795157535335_1d384228.jpg")
REF_IMG_2 = Path(r"C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/.user_uploaded/media_1795157535344_2e7817ea.jpg")
REF_VIDEO = Path(r"C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/.user_uploaded/media_1795157535016_5f34bd79.mp4")
OUT_FRAMES_DIR = Path(r"C:/Users/pgu51/.gemini/antigravity/brain/27681774-2010-4cc6-b103-909a164e6c4b/scratch/ref_frames")
OUT_JSON = Path(r"d:/Dev/ClouDream/Tools/ReferenceAnalysis/reference_metrics_raw.json")


def srgb_to_linear_val(c: np.ndarray) -> np.ndarray:
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def linear_to_srgb_val(c: np.ndarray) -> np.ndarray:
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * (c ** (1.0 / 2.4)) - 0.055)


def rgb_u8_to_cielab_float(rgb_u8: np.ndarray) -> np.ndarray:
    """Convert uint8 RGB [0..255] to true CIE L*a*b* (D65): L in [0,100], a,b in [-128,127]."""
    rgb_f = rgb_u8.astype(np.float32) / 255.0
    # cv2 expects float32 BGR in [0,1] for exact float Lab conversion
    bgr_f = rgb_f[..., ::-1]
    lab = cv2.cvtColor(bgr_f, cv2.COLOR_BGR2Lab)
    return lab


def lab_stats_to_dict(rgb_pixels: np.ndarray, lab_pixels: np.ndarray) -> dict:
    if len(rgb_pixels) == 0:
        return {"count": 0}
    med_rgb = np.median(rgb_pixels, axis=0)
    mean_rgb = np.mean(rgb_pixels, axis=0)
    med_lab = np.median(lab_pixels, axis=0)
    mean_lab = np.mean(lab_pixels, axis=0)
    p10_lab = np.percentile(lab_pixels, 10, axis=0)
    p90_lab = np.percentile(lab_pixels, 90, axis=0)

    L, a, b = float(med_lab[0]), float(med_lab[1]), float(med_lab[2])
    chroma = float(math.hypot(a, b))
    hue_deg = float((math.degrees(math.atan2(b, a)) + 360.0) % 360.0)

    # Also compute pixel-wise chroma and hue stats
    pix_c = np.hypot(lab_pixels[:, 1], lab_pixels[:, 2])
    pix_h = (np.degrees(np.arctan2(lab_pixels[:, 2], lab_pixels[:, 1])) + 360.0) % 360.0
    # Circular mean hue
    h_rad = np.radians(pix_h)
    circ_hue = float((math.degrees(math.atan2(np.mean(np.sin(h_rad)), np.mean(np.cos(h_rad)))) + 360.0) % 360.0)

    r_u8, g_u8, b_u8 = [int(round(x)) for x in med_rgb]
    srgb_norm = np.array([r_u8, g_u8, b_u8], dtype=np.float64) / 255.0
    lin_rgb = srgb_to_linear_val(srgb_norm)

    return {
        "count": int(len(rgb_pixels)),
        "hex": f"#{r_u8:02X}{g_u8:02X}{b_u8:02X}",
        "srgb_u8": [r_u8, g_u8, b_u8],
        "srgb_norm": [round(float(x), 4) for x in srgb_norm],
        "linear_rgb": [round(float(x), 4) for x in lin_rgb],
        "lab_median": [round(L, 2), round(a, 2), round(b, 2)],
        "lab_mean": [round(float(mean_lab[0]), 2), round(float(mean_lab[1]), 2), round(float(mean_lab[2]), 2)],
        "lab_p10": [round(float(x), 2) for x in p10_lab],
        "lab_p90": [round(float(x), 2) for x in p90_lab],
        "chroma_median": round(float(np.median(pix_c)), 2),
        "chroma_from_med_ab": round(chroma, 2),
        "chroma_p10": round(float(np.percentile(pix_c, 10)), 2),
        "chroma_p90": round(float(np.percentile(pix_c, 90)), 2),
        "hue_deg_circular": round(circ_hue, 2),
        "hue_deg_from_med_ab": round(hue_deg, 2),
    }


def segment_sky_and_cloud(rgb_u8: np.ndarray, lab: np.ndarray):
    """
    Segment clean sky vs cloud pixels in a stylized cerulean-sky / warm-cream-and-cyan-cloud image.
    Uses the measured chromaticity & smoothness separation:
    - Sky spans zenith (#47B4DD, Lab~[70,-18,-28], h~235) -> mid (#78D4E8, Lab~[80,-21,-18], h~221)
      -> horizon haze (#A5E8EF, Lab~[86,-18,-11], h~212) -> lower sky rifts (#85CBE0, Lab~[78,-16,-17], h~226).
    - Sky regions have low local luminance roughness (smooth gradients) and higher b*-to-a* blueness (cerulean),
      whereas cloud crevices/shadows are embedded inside textured cloud regions with more turquoise hue (|a*| > |b*|)
      or brighter warm highlights.
    """
    H, W = rgb_u8.shape[:2]
    L = lab[..., 0]
    a = lab[..., 1]
    b = lab[..., 2]
    C = np.hypot(a, b)
    hue_lab = (np.degrees(np.arctan2(b, a)) + 360.0) % 360.0

    hsv = cv2.cvtColor(rgb_u8, cv2.COLOR_RGB2HSV).astype(np.float32)
    sat = hsv[..., 1] / 255.0

    y_norm = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    y_grid = np.broadcast_to(y_norm, (H, W))

    # Locate sun region: brightest cluster in top 48% of image
    top_L = L.copy()
    top_L[int(H * 0.48):, :] = 0.0
    blur_L = cv2.GaussianBlur(top_L, (31, 31), 0)
    sun_y, sun_x = np.unravel_index(np.argmax(blur_L), blur_L.shape)
    yy, xx = np.mgrid[0:H, 0:W]
    dist_sun = np.hypot((xx - sun_x) / float(W), (yy - sun_y) / float(H))

    sun_core_mask = (L > 95.0) & (dist_sun < 0.055)
    sun_corona_mask = (dist_sun >= 0.03) & (dist_sun < 0.13) & (L > 86.0) & (b > -10.0)

    # Local Lab gradient and local L* std (roughness) at normalized scale
    L_blur = cv2.GaussianBlur(L, (9, 9), 0)
    L_sq_blur = cv2.GaussianBlur(L * L, (9, 9), 0)
    local_std_L = np.sqrt(np.maximum(0.0, L_sq_blur - L_blur * L_blur))

    gx = cv2.Sobel(L / 100.0, cv2.CV_32F, 1, 0, ksize=3) / 4.0
    gy = cv2.Sobel(L / 100.0, cv2.CV_32F, 0, 1, ksize=3) / 4.0
    grad_L = np.hypot(gx, gy)

    # Candidate sky pixels across the 4 sky zones:
    # 1. Zenith & Upper Azure Sky (h in [218, 260], strong blue b < -17, C > 22)
    zenith_sky = (
        (y_grid < 0.55) &
        (b < -17.0) &
        (C > 22.0) &
        (hue_lab > 215.0) & (hue_lab < 262.0) &
        (L > 45.0) & (L < 86.0)
    )
    # 2. Mid-Sky & Open Corridors (smooth bright cerulean-cyan, y < 0.68)
    mid_sky = (
        (y_grid < 0.68) &
        (b < -13.0) &
        (C > 19.5) &
        (hue_lab > 212.0) & (hue_lab < 258.0) &
        (L > 52.0) & (L < 88.5) &
        (local_std_L < 2.4)
    )
    # 3. Horizon Haze Sky (bright misty cyan right near horizon band 0.34..0.64, very smooth)
    horizon_sky = (
        (y_grid >= 0.34) & (y_grid < 0.64) &
        (b < -8.5) & (a < -12.0) &
        (C > 18.0) &
        (hue_lab > 198.0) & (hue_lab < 245.0) &
        (L >= 76.0) & (L < 92.0) &
        (local_std_L < 1.4) & (grad_L < 0.018)
    )
    # 4. Lower Sky Rifts (blue sky seen through gaps in lower cloud floor: cerulean hue > 221, smooth!)
    # Note: cloud crevices in foreground have hue ~205-221 (more greenish) and higher local roughness,
    # whereas lower sky rifts are smoother and more cerulean (hue >= 221, b <= -14.5, local_std_L < 1.8)
    lower_rift_sky = (
        (y_grid >= 0.60) &
        (b < -14.5) &
        (C > 20.5) &
        (hue_lab >= 221.5) & (hue_lab < 258.0) &
        (L > 55.0) & (L < 85.0) &
        (local_std_L < 1.8)
    )

    raw_sky = (zenith_sky | mid_sky | horizon_sky | lower_rift_sky) & (~sun_core_mask) & (~sun_corona_mask)

    # Filter out small isolated patches (cloud crevices occasionally mimic sky in tiny pockets)
    # Keep connected components of sky >= 0.12% of total image pixels
    k3 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3, 3))
    clean_u8 = cv2.morphologyEx(raw_sky.astype(np.uint8), cv2.MORPH_OPEN, k3)
    num_labels, labels, stats, _ = cv2.connectedComponentsWithStats(clean_u8, connectivity=8)
    min_area = int(H * W * 0.0012)
    sky_mask = np.zeros((H, W), dtype=bool)
    for lbl in range(1, num_labels):
        if stats[lbl, cv2.CC_STAT_AREA] >= min_area:
            sky_mask |= (labels == lbl)

    # Slight closing to heal 1px anti-aliased edge cracks
    sky_mask = cv2.morphologyEx(sky_mask.astype(np.uint8), cv2.MORPH_CLOSE, k3).astype(bool)
    sky_mask = sky_mask & (~sun_core_mask) & (~sun_corona_mask)
    cloud_mask = (~sky_mask) & (~sun_core_mask) & (~sun_corona_mask)

    if np.sum(sky_mask) > 100:
        sky_L_med = float(np.median(L[sky_mask]))
        sky_a_med = float(np.median(a[sky_mask]))
        sky_b_med = float(np.median(b[sky_mask]))
    else:
        sky_L_med, sky_a_med, sky_b_med = 74.0, -18.0, -24.0

    return {
        "sky_mask": sky_mask,
        "cloud_mask": cloud_mask,
        "sun_core_mask": sun_core_mask,
        "sun_corona_mask": sun_corona_mask,
        "sun_xy_norm": [round(float(sun_x / W), 4), round(float(sun_y / H), 4)],
        "sky_seed_lab": [round(sky_L_med, 2), round(sky_a_med, 2), round(sky_b_med, 2)],
    }


def analyze_image(rgb_u8: np.ndarray, name: str) -> dict:
    H, W = rgb_u8.shape[:2]
    lab = rgb_u8_to_cielab_float(rgb_u8)
    L, a, b = lab[..., 0], lab[..., 1], lab[..., 2]
    C = np.hypot(a, b)
    hue_lab = (np.degrees(np.arctan2(b, a)) + 360.0) % 360.0

    seg = segment_sky_and_cloud(rgb_u8, lab)
    sky_mask = seg["sky_mask"]
    cloud_mask = seg["cloud_mask"]
    sun_core_mask = seg["sun_core_mask"]
    sun_corona_mask = seg["sun_corona_mask"]

    y_norm = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    y_grid = np.broadcast_to(y_norm, (H, W))

    # --- 1. PALETTE EXTRACTION ---
    # Sky zenith (top 22%), sky mid (22-55%), horizon haze (brightest/cyanest sky in 38-68%)
    sky_zenith_m = sky_mask & (y_grid < 0.22)
    sky_mid_m = sky_mask & (y_grid >= 0.22) & (y_grid < 0.52)
    # Horizon haze: lower-mid sky pixels (40-72%) with higher L* (>78) or softer cyan
    horizon_haze_m = sky_mask & (y_grid >= 0.38) & (y_grid < 0.72) & (L > np.percentile(L[sky_mask], 65) if np.any(sky_mask) else L > 78)

    # Cloud zones (focus mid & foreground clouds, plus upper cirrus & lower deck)
    # Sunlit crest: bright warm cloud pixels (L >= 92, b* >= -1.0)
    cloud_crest_m = cloud_mask & (L >= 92.0) & (b >= -1.0)
    if np.sum(cloud_crest_m) < 200:
        cloud_crest_m = cloud_mask & (L >= np.percentile(L[cloud_mask], 80))

    # Warm terminator / peach bounce: subtle warm-pink/peach transition (a* > 0.8 and b* > 2.5 and 80 <= L < 95)
    cloud_term_m = cloud_mask & (a > 0.5) & (b > 2.0) & (L >= 78.0) & (L < 95.5)
    if np.sum(cloud_term_m) < 100:
        cloud_term_m = cloud_mask & (b > 3.5) & (L >= 82.0) & (L < 95.5)

    # Cloud shadow body: shaded cloud pixels (clearly cyan/blue-shifted, b* < -4.0, L in [64, 88])
    cloud_shadow_all = cloud_mask & (b < -4.0) & (L < 89.0) & (L > 45.0)
    if np.sum(cloud_shadow_all) > 500:
        sh_L_p20 = np.percentile(L[cloud_shadow_all], 20)
        sh_L_p85 = np.percentile(L[cloud_shadow_all], 85)
        cloud_shadow_body_m = cloud_shadow_all & (L >= sh_L_p20) & (L <= sh_L_p85)
        cloud_crevice_ao_m = cloud_shadow_all & (L < sh_L_p20)
    else:
        cloud_shadow_body_m = cloud_shadow_all
        cloud_crevice_ao_m = cloud_mask & (L < 72.0)

    # Backlit golden SSS rim: bright warm pixels near sun (dist_sun < 0.28, L > 90, b* > 4.0)
    yy, xx = np.mgrid[0:H, 0:W]
    sun_x_px, sun_y_px = seg["sun_xy_norm"][0] * W, seg["sun_xy_norm"][1] * H
    dist_sun = np.hypot((xx - sun_x_px) / float(W), (yy - sun_y_px) / float(H))
    sss_rim_m = cloud_mask & (dist_sun < 0.30) & (L > 89.0) & (b > 4.5)

    # Lower deck top & shadow (bottom 32% of frame)
    lower_deck_top_m = cloud_mask & (y_grid >= 0.68) & (L >= 90.0) & (b >= -2.0)
    lower_deck_shadow_m = cloud_mask & (y_grid >= 0.68) & (L < 88.0) & (b < -4.0)

    # Upper cirrus wisps (top 30% of frame, excluding sun corona and huge left foreground cumulus if present)
    # Cirrus in upper sky has cloud_mask in y < 0.30 and x > 0.25 (away from massive left tower in img1)
    upper_cirrus_m = cloud_mask & (y_grid < 0.30) & (xx > W * 0.25) & (dist_sun > 0.14)
    if np.sum(upper_cirrus_m) < 100:
        upper_cirrus_m = cloud_mask & (y_grid < 0.30) & (dist_sun > 0.14)

    # Muddy-grey shadow check: fraction of cloud shadow pixels with low chroma (C* < 8.0)
    if np.sum(cloud_shadow_all) > 0:
        sh_chroma = C[cloud_shadow_all]
        muddy_grey_frac = float(np.mean(sh_chroma < 8.0))
        shadow_cyan_frac = float(np.mean((hue_lab[cloud_shadow_all] >= 180.0) & (hue_lab[cloud_shadow_all] <= 255.0)))
    else:
        muddy_grey_frac = 0.0
        shadow_cyan_frac = 0.0

    palette = {
        "sky_zenith": lab_stats_to_dict(rgb_u8[sky_zenith_m], lab[sky_zenith_m]),
        "sky_mid": lab_stats_to_dict(rgb_u8[sky_mid_m], lab[sky_mid_m]),
        "horizon_haze": lab_stats_to_dict(rgb_u8[horizon_haze_m], lab[horizon_haze_m]),
        "sun_core": lab_stats_to_dict(rgb_u8[sun_core_mask], lab[sun_core_mask]),
        "sun_corona": lab_stats_to_dict(rgb_u8[sun_corona_mask], lab[sun_corona_mask]),
        "cloud_sunlit_crest": lab_stats_to_dict(rgb_u8[cloud_crest_m], lab[cloud_crest_m]),
        "cloud_warm_terminator": lab_stats_to_dict(rgb_u8[cloud_term_m], lab[cloud_term_m]),
        "cloud_backlit_sss_rim": lab_stats_to_dict(rgb_u8[sss_rim_m], lab[sss_rim_m]),
        "cloud_shadow_body": lab_stats_to_dict(rgb_u8[cloud_shadow_body_m], lab[cloud_shadow_body_m]),
        "cloud_crevice_ao": lab_stats_to_dict(rgb_u8[cloud_crevice_ao_m], lab[cloud_crevice_ao_m]),
        "lower_deck_top": lab_stats_to_dict(rgb_u8[lower_deck_top_m], lab[lower_deck_top_m]),
        "lower_deck_shadow": lab_stats_to_dict(rgb_u8[lower_deck_shadow_m], lab[lower_deck_shadow_m]),
        "upper_cirrus": lab_stats_to_dict(rgb_u8[upper_cirrus_m], lab[upper_cirrus_m]),
    }

    # --- 2. SILHOUETTE & SURFACE EDGE SHARPNESS PROFILE ---
    # Normalize image to 1024px width for resolution-invariant edge & frequency measurement
    scale = 1024.0 / float(W)
    nW = 1024
    nH = int(round(H * scale))
    rgb_n = cv2.resize(rgb_u8, (nW, nH), interpolation=cv2.INTER_AREA)
    cloud_n = cv2.resize(cloud_mask.astype(np.uint8), (nW, nH), interpolation=cv2.INTER_NEAREST).astype(bool)
    sky_n = cv2.resize(sky_mask.astype(np.uint8), (nW, nH), interpolation=cv2.INTER_NEAREST).astype(bool)

    lab_n = rgb_u8_to_cielab_float(rgb_n)
    # Use both luminance L/100 and chroma-aware color gradient (so blue-sky vs cyan-cloud boundary is captured accurately!)
    L_n = lab_n[..., 0] / 100.0
    a_n = lab_n[..., 1] / 100.0
    b_n = lab_n[..., 2] / 100.0

    def sobel_mag(ch):
        gx = cv2.Sobel(ch, cv2.CV_32F, 1, 0, ksize=3) / 4.0  # normalized [-1, 1] per pixel diff
        gy = cv2.Sobel(ch, cv2.CV_32F, 0, 1, ksize=3) / 4.0
        return np.hypot(gx, gy)

    grad_L = sobel_mag(L_n)
    grad_color = np.sqrt(sobel_mag(L_n) ** 2 + sobel_mag(a_n) ** 2 + sobel_mag(b_n) ** 2)

    # Boundary band: pixels within 2px of cloud-sky border
    k3 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
    dil_c = cv2.dilate(cloud_n.astype(np.uint8), k3).astype(bool)
    dil_s = cv2.dilate(sky_n.astype(np.uint8), k3).astype(bool)
    boundary_mask = dil_c & dil_s

    # Interior cloud mask (eroded 6px away from sky)
    k11 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (11, 11))
    interior_cloud_mask = cv2.erode(cloud_n.astype(np.uint8), k11).astype(bool)

    if np.sum(boundary_mask) > 50:
        bg_L = grad_L[boundary_mask]
        bg_C = grad_color[boundary_mask]
        edge_metrics = {
            "boundary_pixel_count": int(np.sum(boundary_mask)),
            "sobel_L_p50": round(float(np.percentile(bg_L, 50)), 4),
            "sobel_L_p75": round(float(np.percentile(bg_L, 75)), 4),
            "sobel_L_p90": round(float(np.percentile(bg_L, 90)), 4),
            "sobel_L_p98": round(float(np.percentile(bg_L, 98)), 4),
            "sobel_lab_p50": round(float(np.percentile(bg_C, 50)), 4),
            "sobel_lab_p75": round(float(np.percentile(bg_C, 75)), 4),
            "sobel_lab_p90": round(float(np.percentile(bg_C, 90)), 4),
            "sobel_lab_p98": round(float(np.percentile(bg_C, 98)), 4),
        }
    else:
        edge_metrics = {"boundary_pixel_count": 0}

    if np.sum(interior_cloud_mask) > 50:
        ig_L = grad_L[interior_cloud_mask]
        ig_C = grad_color[interior_cloud_mask]
        edge_metrics["interior_sobel_L_p50"] = round(float(np.percentile(ig_L, 50)), 4)
        edge_metrics["interior_sobel_L_p90"] = round(float(np.percentile(ig_L, 90)), 4)
        edge_metrics["interior_sobel_lab_p50"] = round(float(np.percentile(ig_C, 50)), 4)
        edge_metrics["interior_sobel_lab_p90"] = round(float(np.percentile(ig_C, 90)), 4)
        if edge_metrics.get("sobel_lab_p90", 0) > 0 and edge_metrics["interior_sobel_lab_p50"] > 1e-6:
            edge_metrics["boundary_to_interior_sharpness_ratio"] = round(
                edge_metrics["sobel_lab_p90"] / edge_metrics["interior_sobel_lab_p50"], 2
            )

    # --- 3. MULTI-SCALE SPATIAL FREQUENCY / LOBE SCALE SPECTRUM ---
    # 3a. Radial 2D FFT on luminance (Hann windowed to prevent border leakage)
    # Focus on normalized 1024x(nH) luminance weighted smoothly
    win_y = np.hanning(nH)[:, None]
    win_x = np.hanning(nW)[None, :]
    L_zero = (L_n - np.mean(L_n)) * (win_y * win_x)
    fft2 = np.fft.fftshift(np.fft.fft2(L_zero))
    psd = np.abs(fft2) ** 2

    fy = np.fft.fftshift(np.fft.fftfreq(nH)) * nW  # cycles per image width (isotropic)
    fx = np.fft.fftshift(np.fft.fftfreq(nW)) * nW
    FX, FY = np.meshgrid(fx, fy)
    freq_r = np.hypot(FX, FY)

    # Frequency bands (cycles per 1024px image width):
    # macro_tower: [2, 8), medium_lobes: [8, 24), fine_cauliflower: [24, 64), micro_detail: [64, 160), hf_noise: [160, 512)
    bands = {
        "macro_tower_2_8": (2.0, 8.0),
        "medium_lobes_8_24": (8.0, 24.0),
        "fine_cauliflower_24_64": (24.0, 64.0),
        "micro_detail_64_160": (64.0, 160.0),
        "hf_noise_160_512": (160.0, 512.0),
    }
    total_band_e = float(np.sum(psd[(freq_r >= 2.0) & (freq_r < 512.0)])) + 1e-12
    fft_spectrum = {}
    for bname, (f0, f1) in bands.items():
        e = float(np.sum(psd[(freq_r >= f0) & (freq_r < f1)]))
        fft_spectrum[bname] = round(e / total_band_e, 5)

    # Spectral slope (1/f^beta fit in log-log space over [4, 128] cpiw)
    r_bins = np.logspace(np.log10(4.0), np.log10(128.0), 25)
    bin_f, bin_p = [], []
    for i in range(len(r_bins) - 1):
        m = (freq_r >= r_bins[i]) & (freq_r < r_bins[i + 1])
        if np.any(m):
            bin_f.append(0.5 * (r_bins[i] + r_bins[i + 1]))
            bin_p.append(float(np.mean(psd[m])) + 1e-12)
    if len(bin_f) >= 5:
        slope, intercept = np.polyfit(np.log10(bin_f), np.log10(bin_p), 1)
        fft_spectrum["spectral_slope_beta"] = round(float(-slope), 3)

    # 3b. 5-level Laplacian Pyramid energy on cloud-masked Lab luminance
    # Measures energy at octaves: L0 (1-2px), L1 (2-4px), L2 (4-8px), L3 (8-16px), L4 (16-32px), L5 (32-64px)
    cur = L_n.astype(np.float32)
    cur_m = cloud_n.astype(np.float32)
    lap_energies = []
    for lvl in range(6):
        down = cv2.pyrDown(cur)
        up = cv2.pyrUp(down, dstsize=(cur.shape[1], cur.shape[0]))
        lap = cur - up
        w_sum = float(np.sum(cur_m)) + 1e-6
        e = float(np.sum((lap ** 2) * cur_m) / w_sum)
        lap_energies.append(e)
        cur = down
        cur_m = cv2.resize(cur_m, (down.shape[1], down.shape[0]), interpolation=cv2.INTER_AREA)

    lap_sum = sum(lap_energies) + 1e-12
    lap_norm = [round(e / lap_sum, 5) for e in lap_energies]
    laplacian_pyramid = {
        "L0_micro_1_2px": lap_norm[0],
        "L1_fine_edge_2_4px": lap_norm[1],
        "L2_fine_bump_4_8px": lap_norm[2],
        "L3_small_lobe_8_16px": lap_norm[3],
        "L4_med_lobe_16_32px": lap_norm[4],
        "L5_macro_lobe_32_64px": lap_norm[5],
        "raw_rms_total": round(float(math.sqrt(lap_sum)), 5),
    }

    # --- 4. MULTI-STRATA COVERAGE BY VERTICAL BAND ---
    upper_slice = slice(0, int(H * 0.30))
    mid_slice = slice(int(H * 0.30), int(H * 0.70))
    lower_slice = slice(int(H * 0.70), H)

    def band_cov(sl):
        cm = cloud_mask[sl, :]
        sm = sky_mask[sl, :]
        tot = cm.size
        return {
            "cloud_pct": round(float(np.sum(cm) / tot * 100.0), 2),
            "sky_pct": round(float(np.sum(sm) / tot * 100.0), 2),
        }

    # Horizontal corridor metric in mid band: find contiguous sky columns/runs per scanline
    mid_sky = sky_mask[mid_slice, :]
    corridor_widths = []
    for row in mid_sky[::4]:
        # find max contiguous run of sky in this row
        padded = np.concatenate([[0], row.astype(np.int32), [0]])
        diff = np.diff(padded)
        starts = np.where(diff == 1)[0]
        ends = np.where(diff == -1)[0]
        if len(starts) > 0:
            corridor_widths.append(float(np.max(ends - starts) / W * 100.0))
        else:
            corridor_widths.append(0.0)

    strata = {
        "overall_cloud_pct": round(float(np.mean(cloud_mask) * 100.0), 2),
        "overall_sky_pct": round(float(np.mean(sky_mask) * 100.0), 2),
        "upper_band_0_30": band_cov(upper_slice),
        "mid_band_30_70": band_cov(mid_slice),
        "lower_band_70_100": band_cov(lower_slice),
        "mid_max_corridor_width_pct_median": round(float(np.median(corridor_widths)), 2),
        "mid_max_corridor_width_pct_p90": round(float(np.percentile(corridor_widths, 90)), 2),
    }

    return {
        "name": name,
        "resolution": [W, H],
        "sun_xy_norm": seg["sun_xy_norm"],
        "shadow_quality": {
            "muddy_grey_frac_C_lt_8": round(muddy_grey_frac, 4),
            "cyan_hue_180_255_frac": round(shadow_cyan_frac, 4),
        },
        "palette": palette,
        "edge_sharpness": edge_metrics,
        "fft_lobe_spectrum": fft_spectrum,
        "laplacian_pyramid": laplacian_pyramid,
        "strata_coverage": strata,
    }


def extract_and_analyze_video(video_path: Path, out_dir: Path, num_frames: int = 12):
    out_dir.mkdir(parents=True, exist_ok=True)
    cap = cv2.VideoCapture(str(video_path))
    if not cap.isOpened():
        raise RuntimeError(f"Failed to open video: {video_path}")

    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    total_frames = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    width = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
    height = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
    duration = total_frames / fps if fps > 0 else 0.0

    # Evenly spaced frame indices from 0 to total_frames - 1
    indices = np.linspace(0, max(0, total_frames - 1), num_frames, dtype=int).tolist()
    saved_frames = []
    frame_rgbs = []

    for idx_i, fidx in enumerate(indices):
        cap.set(cv2.CAP_PROP_POS_FRAMES, fidx)
        ok, bgr = cap.read()
        if not ok or bgr is None:
            continue
        out_path = out_dir / f"frame_{idx_i:02d}_f{fidx:04d}.png"
        cv2.imwrite(str(out_path), bgr)
        rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
        frame_rgbs.append((idx_i, fidx, fidx / fps, str(out_path), rgb))
        saved_frames.append({
            "index": idx_i,
            "frame_number": int(fidx),
            "timestamp_sec": round(float(fidx / fps), 3),
            "path": str(out_path),
        })

    # Also sample a dense consecutive pair burst around 25%, 50%, 75% for accurate optical flow & stability
    motion_samples = []
    sample_centers = [int(total_frames * p) for p in [0.15, 0.35, 0.55, 0.75, 0.88]]
    step_gap = max(1, int(round(fps * 0.1)))  # ~0.1s gap (~3 frames)

    flow_stats_all = []
    for f0 in sample_centers:
        f1 = min(total_frames - 1, f0 + step_gap)
        if f1 <= f0:
            continue
        cap.set(cv2.CAP_PROP_POS_FRAMES, f0)
        ok0, bgr0 = cap.read()
        cap.set(cv2.CAP_PROP_POS_FRAMES, f1)
        ok1, bgr1 = cap.read()
        if not (ok0 and ok1):
            continue

        # Resize to 640 wide for fast accurate dense Farneback optical flow
        sw = 640
        sh = int(round(height * (sw / float(width))))
        g0 = cv2.cvtColor(cv2.resize(bgr0, (sw, sh)), cv2.COLOR_BGR2GRAY)
        g1 = cv2.cvtColor(cv2.resize(bgr1, (sw, sh)), cv2.COLOR_BGR2GRAY)
        flow = cv2.calcOpticalFlowFarneback(g0, g1, None, 0.5, 3, 15, 3, 5, 1.2, 0)

        fx_flow = flow[..., 0]
        fy_flow = flow[..., 1]
        mag = np.hypot(fx_flow, fy_flow)

        # Estimate divergence (forward dolly/zoom produces outward radial flow from Focus of Expansion)
        yy, xx = np.mgrid[0:sh, 0:sw].astype(np.float32)
        cx, cy = sw * 0.5, sh * 0.5
        rx = (xx - cx) / (sw * 0.5)
        ry = (yy - cy) / (sh * 0.5)
        r_len = np.hypot(rx, ry) + 1e-5
        radial_dot = (fx_flow * rx + fy_flow * ry) / r_len

        # Parallax by strata band: upper (0-30%), mid-center (30-65%, x 25-75%), mid-sides (fg towers), lower deck (70-100%)
        upper_mag = float(np.median(mag[0:int(sh * 0.30), :]))
        mid_center_mag = float(np.median(mag[int(sh * 0.30):int(sh * 0.68), int(sw * 0.25):int(sw * 0.75)]))
        mid_edge_mag = float(np.median(np.concatenate([
            mag[int(sh * 0.25):int(sh * 0.75), :int(sw * 0.22)].ravel(),
            mag[int(sh * 0.25):int(sh * 0.75), int(sw * 0.78):].ravel(),
        ])))
        lower_mag = float(np.median(mag[int(sh * 0.70):, :]))

        # Warp g0 forward with flow and measure photometric consistency (1 - MAE/255) -> volumetric stability!
        map_x = (xx - fx_flow).astype(np.float32)
        map_y = (yy - fy_flow).astype(np.float32)
        warped_g0 = cv2.remap(g0, map_x, map_y, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        # Inner 80% crop to avoid border occlusions
        y0c, y1c = int(sh * 0.1), int(sh * 0.9)
        x0c, x1c = int(sw * 0.1), int(sw * 0.9)
        diff = np.abs(warped_g0[y0c:y1c, x0c:x1c].astype(np.float32) - g1[y0c:y1c, x0c:x1c].astype(np.float32)) / 255.0
        warp_consistency = float(1.0 - np.mean(diff))
        warp_p95_err = float(np.percentile(diff, 95))

        flow_stats_all.append({
            "t_sec": round(float(f0 / fps), 2),
            "dt_sec": round(float((f1 - f0) / fps), 3),
            "mean_dx_px": round(float(np.mean(fx_flow)), 3),
            "mean_dy_px": round(float(np.mean(fy_flow)), 3),
            "mean_radial_divergence": round(float(np.mean(radial_dot)), 3),
            "upper_strata_flow_px": round(upper_mag, 3),
            "mid_center_flow_px": round(mid_center_mag, 3),
            "mid_edge_fg_flow_px": round(mid_edge_mag, 3),
            "lower_deck_flow_px": round(lower_mag, 3),
            "foreground_to_sky_parallax_ratio": round(float(mid_edge_mag / (upper_mag + 1e-4)), 2),
            "lower_to_sky_parallax_ratio": round(float(lower_mag / (upper_mag + 1e-4)), 2),
            "volumetric_warp_consistency": round(warp_consistency, 4),
            "volumetric_warp_p95_err": round(warp_p95_err, 4),
        })

    cap.release()

    # Analyze all extracted keyframes
    frame_analyses = []
    for idx_i, fidx, t_sec, fpath, rgb in frame_rgbs:
        fa = analyze_image(rgb, f"video_frame_{idx_i:02d}")
        fa["frame_number"] = int(fidx)
        fa["timestamp_sec"] = round(float(t_sec), 3)
        fa["path"] = fpath
        frame_analyses.append(fa)

    # Aggregate temporal stability of palette across video frames
    def median_zone_lab(zone):
        vals = [f["palette"][zone]["lab_median"] for f in frame_analyses if f["palette"][zone].get("count", 0) > 50]
        if not vals:
            return None
        arr = np.array(vals)
        med = np.median(arr, axis=0)
        dE = np.linalg.norm(arr - med, axis=1)
        return {
            "median_lab": [round(float(x), 2) for x in med],
            "temporal_deltaE_mean": round(float(np.mean(dE)), 2),
            "temporal_deltaE_max": round(float(np.max(dE)), 2),
            "frames_present": len(vals),
        }

    temporal_palette = {
        z: median_zone_lab(z)
        for z in [
            "sky_zenith", "sky_mid", "cloud_sunlit_crest", "cloud_warm_terminator",
            "cloud_shadow_body", "cloud_crevice_ao", "lower_deck_top", "upper_cirrus"
        ]
    }

    return {
        "video_metadata": {
            "path": str(video_path),
            "width": width,
            "height": height,
            "fps": round(float(fps), 3),
            "total_frames": total_frames,
            "duration_sec": round(float(duration), 3),
        },
        "extracted_frames": saved_frames,
        "motion_and_parallax": flow_stats_all,
        "temporal_palette_stability": temporal_palette,
        "frame_analyses": frame_analyses,
    }


def main():
    OUT_JSON.parent.mkdir(parents=True, exist_ok=True)
    results = {}

    for label, img_path in [("image_1", REF_IMG_1), ("image_2", REF_IMG_2)]:
        bgr = cv2.imread(str(img_path))
        if bgr is None:
            raise RuntimeError(f"Failed to read {img_path}")
        rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
        results[label] = analyze_image(rgb, label)
        print(f"Analyzed {label}: {rgb.shape[1]}x{rgb.shape[0]}")

    video_res = extract_and_analyze_video(REF_VIDEO, OUT_FRAMES_DIR, num_frames=12)
    results["video"] = video_res
    print(f"Extracted {len(video_res['extracted_frames'])} video frames to {OUT_FRAMES_DIR}")
    print(f"Video metadata: {video_res['video_metadata']}")

    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(results, f, indent=2)
    print(f"Saved raw metrics JSON to {OUT_JSON}")


if __name__ == "__main__":
    main()
