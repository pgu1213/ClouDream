#!/usr/bin/env python3
"""
ClouDream Objective Render & Telemetry Verifier (verify_cloud_render.py)
Evaluates Unity capture PNG(s) (or a capture directory) + optional telemetry JSON
against raw reference metrics extracted in Docs/CloudSystemV2/01_RawReferenceMetrics.md.

Outputs deterministic JSON and Markdown pass/fail scorecards.
Exit code: 0 if OVERALL PASS, 1 if OVERALL FAIL.
"""

import argparse
import json
import math
import re
import sys
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import cv2
import numpy as np


# =============================================================================
# REFERENCE TARGETS (Derived directly from Image 1, Image 2, and 12 Video Frames)
# =============================================================================
REF_PALETTE_LAB = {
    "sky_zenith":            (71.5, -18.2, -23.5),
    "sky_mid":               (78.2, -19.2, -17.4),
    "horizon_haze":          (81.3, -17.4, -14.3),
    "cloud_sunlit_crest":    (95.4,   1.1,   8.1),
    "cloud_warm_terminator": (93.8,   2.9,   7.2),
    "cloud_shadow_body":     (81.8, -13.6,  -9.8),
    "cloud_crevice_ao":      (76.0, -18.5, -13.9),
    "lower_deck_top":        (94.4,   1.0,   8.1),
    "lower_deck_shadow":     (79.7, -15.6, -11.2),
    "upper_cirrus":          (85.4,  -5.7,  -5.7),
}

THRESHOLDS = {
    # Pillar 1: Color Palette ΔE76 (mean across detected core zones)
    "palette_mean_deltaE_max": 12.0,
    "palette_core_zone_deltaE_max": 18.0,

    # Pillar 2: Shadow Chroma & Hue (Zero Muddy Grey)
    "shadow_muddy_grey_frac_max": 0.15,
    "shadow_cyan_hue_frac_min": 0.82,
    "shadow_chroma_min": 12.0,
    "shadow_hue_min_deg": 188.0,
    "shadow_hue_max_deg": 242.0,
    "shadow_L_min": 60.0,
    "shadow_L_max": 90.0,

    # Pillar 3: Silhouette & Surface Edge Sharpness (Normalized @ 1024px)
    "sobel_L_p90_min": 0.035,
    "sobel_L_p90_max": 0.150,
    "sobel_L_p98_min": 0.080,
    "sobel_L_p98_max": 0.250,
    "sobel_lab_p90_min": 0.065,
    "sobel_lab_p90_max": 0.195,
    "interior_sobel_lab_p50_max": 0.042,
    "boundary_to_interior_ratio_min": 2.60,

    # Pillar 4: Multi-Scale Cauliflower Lobe Spectrum
    "fft_med_lobes_min": 0.14,
    "fft_med_lobes_max": 0.46,
    "fft_fine_cauliflower_min": 0.075,
    "fft_fine_cauliflower_max": 0.25,
    "fft_hf_noise_max": 0.085,
    "fft_slope_beta_min": 1.85,
    "fft_slope_beta_max": 2.95,
    "lap_cauliflower_L2_L3_min": 0.20,
    "lap_L0_micro_max": 0.14,

    # Pillar 5: Multi-Strata Coverage (Hero Horizon/Corridor Views)
    "overall_cloud_pct_min": 30.0,
    "overall_cloud_pct_max": 92.0,
    "overall_sky_pct_min": 8.0,
    "upper_sky_pct_min": 18.0,
    "lower_cloud_pct_min": 40.0,
    "mid_cloud_pct_min": 30.0,

    # Pillar 6: Motion & Volumetric Stability (when motion sequence provided)
    "motion_warp_consistency_min": 0.955,
    "motion_parallax_ratio_min": 1.50,
    "motion_temporal_palette_deltaE_max": 5.5,

    # Pillar 7: Telemetry (Performance & World Distribution)
    "fps_min": 60.0,
    "frame_time_ms_max": 16.67,
    "cloud_pass_ms_max": 6.5,
    "cloud_draw_calls_max": 25,
    "clark_evans_R_min": 1.20,
    "clark_evans_R_max": 1.80,
    "corridor_clearance_m_min": 50.0,
}


def rgb_u8_to_cielab_float(rgb_u8: np.ndarray) -> np.ndarray:
    bgr_f = (rgb_u8.astype(np.float32) / 255.0)[..., ::-1]
    return cv2.cvtColor(bgr_f, cv2.COLOR_BGR2Lab)


def delta_e_76(lab1: Tuple[float, float, float], lab2: Tuple[float, float, float]) -> float:
    return float(math.sqrt(
        (lab1[0] - lab2[0]) ** 2 +
        (lab1[1] - lab2[1]) ** 2 +
        (lab1[2] - lab2[2]) ** 2
    ))


def segment_sky_and_cloud(rgb_u8: np.ndarray, lab: np.ndarray) -> Dict[str, Any]:
    """Segment stylized cerulean/azure sky vs cloud structures."""
    H, W = rgb_u8.shape[:2]
    L, a, b = lab[..., 0], lab[..., 1], lab[..., 2]
    C = np.hypot(a, b)
    hue_lab = (np.degrees(np.arctan2(b, a)) + 360.0) % 360.0

    y_norm = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    y_grid = np.broadcast_to(y_norm, (H, W))

    # Detect brightest sun peak in top 50%
    top_L = L.copy()
    top_L[int(H * 0.50):, :] = 0.0
    blur_L = cv2.GaussianBlur(top_L, (31, 31), 0)
    sun_y, sun_x = np.unravel_index(np.argmax(blur_L), blur_L.shape)
    yy, xx = np.mgrid[0:H, 0:W]
    dist_sun = np.hypot((xx - sun_x) / float(W), (yy - sun_y) / float(H))

    sun_core_mask = (L > 95.0) & (dist_sun < 0.055)
    sun_corona_mask = (dist_sun >= 0.03) & (dist_sun < 0.13) & (L > 86.0) & (b > -10.0)

    L_blur = cv2.GaussianBlur(L, (9, 9), 0)
    L_sq_blur = cv2.GaussianBlur(L * L, (9, 9), 0)
    local_std_L = np.sqrt(np.maximum(0.0, L_sq_blur - L_blur * L_blur))

    gx = cv2.Sobel(L / 100.0, cv2.CV_32F, 1, 0, ksize=3) / 4.0
    gy = cv2.Sobel(L / 100.0, cv2.CV_32F, 0, 1, ksize=3) / 4.0
    grad_L = np.hypot(gx, gy)

    # Multi-zone stylized cerulean sky segmentation (also robust to deeper blue Unity skies up to h=280)
    zenith_sky = (
        (y_grid < 0.55) &
        (b < -16.5) &
        (C > 21.0) &
        (hue_lab > 212.0) & (hue_lab < 285.0) &
        (L > 30.0) & (L < 86.5)
    )
    mid_sky = (
        (y_grid < 0.68) &
        (b < -13.0) &
        (C > 19.0) &
        (hue_lab > 210.0) & (hue_lab < 280.0) &
        (L > 38.0) & (L < 88.5) &
        (local_std_L < 2.4)
    )
    horizon_sky = (
        (y_grid >= 0.34) & (y_grid < 0.64) &
        (b < -8.5) & (a < -11.0) &
        (C > 17.5) &
        (hue_lab > 198.0) & (hue_lab < 260.0) &
        (L >= 74.0) & (L < 92.5) &
        (local_std_L < 1.4) & (grad_L < 0.018)
    )
    lower_rift_sky = (
        (y_grid >= 0.60) &
        (b < -14.5) &
        (C > 20.0) &
        (hue_lab >= 221.0) & (hue_lab < 280.0) &
        (L > 42.0) & (L < 85.0) &
        (local_std_L < 1.8)
    )

    raw_sky = (zenith_sky | mid_sky | horizon_sky | lower_rift_sky) & (~sun_core_mask) & (~sun_corona_mask)

    k3 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (3, 3))
    clean_u8 = cv2.morphologyEx(raw_sky.astype(np.uint8), cv2.MORPH_OPEN, k3)
    num_labels, labels, stats, _ = cv2.connectedComponentsWithStats(clean_u8, connectivity=8)
    min_area = int(H * W * 0.0012)
    sky_mask = np.zeros((H, W), dtype=bool)
    for lbl in range(1, num_labels):
        if stats[lbl, cv2.CC_STAT_AREA] >= min_area:
            sky_mask |= (labels == lbl)

    sky_mask = cv2.morphologyEx(sky_mask.astype(np.uint8), cv2.MORPH_CLOSE, k3).astype(bool)
    sky_mask = sky_mask & (~sun_core_mask) & (~sun_corona_mask)
    cloud_mask = (~sky_mask) & (~sun_core_mask) & (~sun_corona_mask)

    return {
        "sky_mask": sky_mask,
        "cloud_mask": cloud_mask,
        "sun_core_mask": sun_core_mask,
        "sun_corona_mask": sun_corona_mask,
        "sun_xy_norm": [round(float(sun_x / W), 4), round(float(sun_y / H), 4)],
    }


def zone_lab_summary(lab_pix: np.ndarray) -> Optional[Dict[str, Any]]:
    if len(lab_pix) < 40:
        return None
    med = np.median(lab_pix, axis=0)
    pix_c = np.hypot(lab_pix[:, 1], lab_pix[:, 2])
    pix_h = (np.degrees(np.arctan2(lab_pix[:, 2], lab_pix[:, 1])) + 360.0) % 360.0
    h_rad = np.radians(pix_h)
    circ_h = float((math.degrees(math.atan2(np.mean(np.sin(h_rad)), np.mean(np.cos(h_rad)))) + 360.0) % 360.0)
    return {
        "count": int(len(lab_pix)),
        "lab_median": [round(float(med[0]), 2), round(float(med[1]), 2), round(float(med[2]), 2)],
        "chroma_median": round(float(np.median(pix_c)), 2),
        "hue_deg": round(circ_h, 2),
    }


def evaluate_single_image(img_path: Path, view_role: str = "hero") -> Dict[str, Any]:
    bgr = cv2.imread(str(img_path))
    if bgr is None:
        raise RuntimeError(f"Could not read image: {img_path}")
    rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
    H, W = rgb.shape[:2]
    lab = rgb_u8_to_cielab_float(rgb)
    L, a, b = lab[..., 0], lab[..., 1], lab[..., 2]
    C = np.hypot(a, b)
    hue_lab = (np.degrees(np.arctan2(b, a)) + 360.0) % 360.0

    seg = segment_sky_and_cloud(rgb, lab)
    sky_mask = seg["sky_mask"]
    cloud_mask = seg["cloud_mask"]

    y_norm = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    y_grid = np.broadcast_to(y_norm, (H, W))
    yy, xx = np.mgrid[0:H, 0:W]
    sun_x_px, sun_y_px = seg["sun_xy_norm"][0] * W, seg["sun_xy_norm"][1] * H
    dist_sun = np.hypot((xx - sun_x_px) / float(W), (yy - sun_y_px) / float(H))

    # --- 1. PALETTE EXTRACTION ---
    sky_zenith_m = sky_mask & (y_grid < 0.25)
    sky_mid_m = sky_mask & (y_grid >= 0.22) & (y_grid < 0.55)
    horizon_haze_m = sky_mask & (y_grid >= 0.36) & (y_grid < 0.72) & (
        L > np.percentile(L[sky_mask], 60) if np.sum(sky_mask) > 100 else L > 76
    )

    cloud_crest_m = cloud_mask & (L >= 90.0) & (b >= -2.0)
    if np.sum(cloud_crest_m) < 150 and np.sum(cloud_mask) > 500:
        cloud_crest_m = cloud_mask & (L >= np.percentile(L[cloud_mask], 82))

    cloud_term_m = cloud_mask & (a > 0.3) & (b > 1.5) & (L >= 76.0) & (L < 96.0)
    if np.sum(cloud_term_m) < 80 and np.sum(cloud_mask) > 500:
        cloud_term_m = cloud_mask & (b > 2.5) & (L >= 78.0) & (L < 95.5)

    # Cloud shadows: ANY shaded cloud pixel (L below top sunlit deciles and < 89)
    # Important: do NOT filter by b < -4 when measuring muddy-grey fraction, otherwise muddy-grey shadows
    # (which have b ~ 0!) would be hidden! Instead identify shadows purely by luminance below sunlit level!
    if np.sum(cloud_mask) > 500:
        crest_L = float(np.percentile(L[cloud_mask], 90))
        shadow_L_ceil = min(88.5, crest_L - 4.5)
        cloud_shadow_all = cloud_mask & (L < shadow_L_ceil) & (L > 20.0)
    else:
        cloud_shadow_all = np.zeros((H, W), dtype=bool)

    if np.sum(cloud_shadow_all) > 200:
        sh_L_p20 = np.percentile(L[cloud_shadow_all], 20)
        sh_L_p85 = np.percentile(L[cloud_shadow_all], 85)
        cloud_shadow_body_m = cloud_shadow_all & (L >= sh_L_p20) & (L <= sh_L_p85)
        cloud_crevice_ao_m = cloud_shadow_all & (L < sh_L_p20)
        # Exclude warm shadowed pixels near terminator when measuring cyan-vs-grey shadow quality
        # Specifically take the cooler 85% of shadow pixels (b < 2.0) or all shadow pixels below median shadow L
        deep_and_mid_sh = cloud_shadow_all & (L <= np.percentile(L[cloud_shadow_all], 75))
        if np.sum(deep_and_mid_sh) > 100:
            muddy_grey_frac = float(np.mean(C[deep_and_mid_sh] < 8.0))
            cyan_hue_frac = float(np.mean((hue_lab[deep_and_mid_sh] >= 180.0) & (hue_lab[deep_and_mid_sh] <= 255.0)))
        else:
            muddy_grey_frac = 1.0
            cyan_hue_frac = 0.0
    else:
        cloud_shadow_body_m = cloud_shadow_all
        cloud_crevice_ao_m = np.zeros((H, W), dtype=bool)
        muddy_grey_frac = 1.0
        cyan_hue_frac = 0.0

    lower_deck_top_m = cloud_mask & (y_grid >= 0.68) & (L >= 89.0) & (b >= -3.0)
    lower_deck_shadow_m = cloud_shadow_all & (y_grid >= 0.68)
    upper_cirrus_m = cloud_mask & (y_grid < 0.30) & (dist_sun > 0.14)

    zone_masks = {
        "sky_zenith": sky_zenith_m,
        "sky_mid": sky_mid_m,
        "horizon_haze": horizon_haze_m,
        "cloud_sunlit_crest": cloud_crest_m,
        "cloud_warm_terminator": cloud_term_m,
        "cloud_shadow_body": cloud_shadow_body_m,
        "cloud_crevice_ao": cloud_crevice_ao_m,
        "lower_deck_top": lower_deck_top_m,
        "lower_deck_shadow": lower_deck_shadow_m,
        "upper_cirrus": upper_cirrus_m,
    }

    palette_eval = {}
    core_zones = ["sky_zenith", "sky_mid", "cloud_sunlit_crest", "cloud_shadow_body", "cloud_crevice_ao"]
    core_dEs = []
    all_dEs = []

    for zname, zmask in zone_masks.items():
        summary = zone_lab_summary(lab[zmask])
        if summary is not None:
            dE = delta_e_76(tuple(summary["lab_median"]), REF_PALETTE_LAB[zname])
            summary["deltaE_vs_ref"] = round(dE, 2)
            summary["ref_lab"] = list(REF_PALETTE_LAB[zname])
            all_dEs.append(dE)
            if zname in core_zones:
                core_dEs.append(dE)
        palette_eval[zname] = summary

    mean_core_dE = round(float(np.mean(core_dEs)), 2) if core_dEs else 99.0
    mean_all_dE = round(float(np.mean(all_dEs)), 2) if all_dEs else 99.0

    # --- 2. SILHOUETTE & SURFACE EDGE SHARPNESS (Normalized @ 1024px) ---
    scale = 1024.0 / float(W)
    nW = 1024
    nH = max(64, int(round(H * scale)))
    rgb_n = cv2.resize(rgb, (nW, nH), interpolation=cv2.INTER_AREA)
    cloud_n = cv2.resize(cloud_mask.astype(np.uint8), (nW, nH), interpolation=cv2.INTER_NEAREST).astype(bool)
    sky_n = cv2.resize(sky_mask.astype(np.uint8), (nW, nH), interpolation=cv2.INTER_NEAREST).astype(bool)

    lab_n = rgb_u8_to_cielab_float(rgb_n)
    L_n = lab_n[..., 0] / 100.0
    a_n = lab_n[..., 1] / 100.0
    b_n = lab_n[..., 2] / 100.0

    def sobel_mag(ch):
        gx = cv2.Sobel(ch, cv2.CV_32F, 1, 0, ksize=3) / 4.0
        gy = cv2.Sobel(ch, cv2.CV_32F, 0, 1, ksize=3) / 4.0
        return np.hypot(gx, gy)

    grad_L = sobel_mag(L_n)
    grad_lab = np.sqrt(grad_L ** 2 + sobel_mag(a_n) ** 2 + sobel_mag(b_n) ** 2)

    k5 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
    boundary_mask = (
        cv2.dilate(cloud_n.astype(np.uint8), k5).astype(bool) &
        cv2.dilate(sky_n.astype(np.uint8), k5).astype(bool)
    )
    k11 = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (11, 11))
    interior_mask = cv2.erode(cloud_n.astype(np.uint8), k11).astype(bool)

    if np.sum(boundary_mask) > 50 and np.sum(interior_mask) > 50:
        bg_L = grad_L[boundary_mask]
        bg_C = grad_lab[boundary_mask]
        ig_C = grad_lab[interior_mask]
        edge_metrics = {
            "boundary_pixels": int(np.sum(boundary_mask)),
            "sobel_L_p50": round(float(np.percentile(bg_L, 50)), 4),
            "sobel_L_p90": round(float(np.percentile(bg_L, 90)), 4),
            "sobel_L_p98": round(float(np.percentile(bg_L, 98)), 4),
            "sobel_lab_p50": round(float(np.percentile(bg_C, 50)), 4),
            "sobel_lab_p90": round(float(np.percentile(bg_C, 90)), 4),
            "sobel_lab_p98": round(float(np.percentile(bg_C, 98)), 4),
            "interior_sobel_lab_p50": round(float(np.percentile(ig_C, 50)), 4),
            "boundary_to_interior_ratio": round(
                float(np.percentile(bg_C, 90) / (np.percentile(ig_C, 50) + 1e-6)), 2
            ),
        }
    else:
        edge_metrics = {
            "boundary_pixels": int(np.sum(boundary_mask)),
            "sobel_L_p50": 0.0, "sobel_L_p90": 0.0, "sobel_L_p98": 0.0,
            "sobel_lab_p50": 0.0, "sobel_lab_p90": 0.0, "sobel_lab_p98": 0.0,
            "interior_sobel_lab_p50": 0.0, "boundary_to_interior_ratio": 0.0,
        }

    # --- 3. MULTI-SCALE SPATIAL FREQUENCY & LAPLACIAN PYRAMID ---
    win = np.hanning(nH)[:, None] * np.hanning(nW)[None, :]
    fft2 = np.fft.fftshift(np.fft.fft2((L_n - np.mean(L_n)) * win))
    psd = np.abs(fft2) ** 2
    fy = np.fft.fftshift(np.fft.fftfreq(nH)) * nW
    fx = np.fft.fftshift(np.fft.fftfreq(nW)) * nW
    FX, FY = np.meshgrid(fx, fy)
    freq_r = np.hypot(FX, FY)

    tot_e = float(np.sum(psd[(freq_r >= 2.0) & (freq_r < 512.0)])) + 1e-12
    fft_metrics = {
        "macro_tower_2_8": round(float(np.sum(psd[(freq_r >= 2.0) & (freq_r < 8.0)]) / tot_e), 4),
        "medium_lobes_8_24": round(float(np.sum(psd[(freq_r >= 8.0) & (freq_r < 24.0)]) / tot_e), 4),
        "fine_cauliflower_24_64": round(float(np.sum(psd[(freq_r >= 24.0) & (freq_r < 64.0)]) / tot_e), 4),
        "micro_detail_64_160": round(float(np.sum(psd[(freq_r >= 64.0) & (freq_r < 160.0)]) / tot_e), 4),
        "hf_noise_160_512": round(float(np.sum(psd[(freq_r >= 160.0) & (freq_r < 512.0)]) / tot_e), 4),
    }

    r_bins = np.logspace(np.log10(4.0), np.log10(128.0), 25)
    bf, bp = [], []
    for i in range(len(r_bins) - 1):
        m = (freq_r >= r_bins[i]) & (freq_r < r_bins[i + 1])
        if np.any(m):
            bf.append(0.5 * (r_bins[i] + r_bins[i + 1]))
            bp.append(float(np.mean(psd[m])) + 1e-12)
    slope = -float(np.polyfit(np.log10(bf), np.log10(bp), 1)[0]) if len(bf) >= 5 else 0.0
    fft_metrics["spectral_slope_beta"] = round(slope, 3)

    cur = L_n.astype(np.float32)
    cur_m = cloud_n.astype(np.float32)
    lap_e = []
    for _ in range(6):
        down = cv2.pyrDown(cur)
        up = cv2.pyrUp(down, dstsize=(cur.shape[1], cur.shape[0]))
        lap = cur - up
        lap_e.append(float(np.sum((lap ** 2) * cur_m) / (float(np.sum(cur_m)) + 1e-6)))
        cur = down
        cur_m = cv2.resize(cur_m, (down.shape[1], down.shape[0]), interpolation=cv2.INTER_AREA)
    lsum = sum(lap_e) + 1e-12
    lnorm = [round(e / lsum, 4) for e in lap_e]
    lap_metrics = {
        "L0_micro": lnorm[0],
        "L1_fine_edge": lnorm[1],
        "L2_fine_bump": lnorm[2],
        "L3_small_lobe": lnorm[3],
        "L4_med_lobe": lnorm[4],
        "L5_macro_lobe": lnorm[5],
        "cauliflower_L2_L3_sum": round(lnorm[2] + lnorm[3], 4),
    }

    # --- 4. MULTI-STRATA COVERAGE ---
    up_sl = slice(0, int(H * 0.30))
    mid_sl = slice(int(H * 0.30), int(H * 0.70))
    lo_sl = slice(int(H * 0.70), H)

    mid_sky = sky_mask[mid_sl, :]
    corridor_runs = []
    for row in mid_sky[::4]:
        padded = np.concatenate([[0], row.astype(np.int32), [0]])
        diff = np.diff(padded)
        starts = np.where(diff == 1)[0]
        ends = np.where(diff == -1)[0]
        corridor_runs.append(float(np.max(ends - starts) / W * 100.0) if len(starts) > 0 else 0.0)

    strata = {
        "overall_cloud_pct": round(float(np.mean(cloud_mask) * 100.0), 2),
        "overall_sky_pct": round(float(np.mean(sky_mask) * 100.0), 2),
        "upper_cloud_pct": round(float(np.mean(cloud_mask[up_sl, :]) * 100.0), 2),
        "upper_sky_pct": round(float(np.mean(sky_mask[up_sl, :]) * 100.0), 2),
        "mid_cloud_pct": round(float(np.mean(cloud_mask[mid_sl, :]) * 100.0), 2),
        "mid_sky_pct": round(float(np.mean(sky_mask[mid_sl, :]) * 100.0), 2),
        "lower_cloud_pct": round(float(np.mean(cloud_mask[lo_sl, :]) * 100.0), 2),
        "lower_sky_pct": round(float(np.mean(sky_mask[lo_sl, :]) * 100.0), 2),
        "mid_corridor_width_p90_pct": round(float(np.percentile(corridor_runs, 90)), 2) if corridor_runs else 0.0,
    }

    # --- 5. PER-IMAGE CHECKS ---
    sh_body = palette_eval.get("cloud_shadow_body") or {}
    sh_c = sh_body.get("chroma_median", 0.0)
    sh_h = sh_body.get("hue_deg", 0.0)
    sh_L = sh_body.get("lab_median", [0.0, 0.0, 0.0])[0]

    checks = {}

    # Pillar 1: Palette ΔE
    checks["palette_deltaE"] = {
        "pass": bool(mean_core_dE <= THRESHOLDS["palette_mean_deltaE_max"]),
        "value": mean_core_dE,
        "target": f"<= {THRESHOLDS['palette_mean_deltaE_max']}",
        "detail": f"core_mean_dE={mean_core_dE}, all_mean_dE={mean_all_dE}",
    }

    # Pillar 2: Shadow Cleanliness (Cerulean-Cyan, Zero Grey Mud)
    shadow_ok = (
        muddy_grey_frac <= THRESHOLDS["shadow_muddy_grey_frac_max"] and
        cyan_hue_frac >= THRESHOLDS["shadow_cyan_hue_frac_min"] and
        sh_c >= THRESHOLDS["shadow_chroma_min"] and
        THRESHOLDS["shadow_hue_min_deg"] <= sh_h <= THRESHOLDS["shadow_hue_max_deg"] and
        THRESHOLDS["shadow_L_min"] <= sh_L <= THRESHOLDS["shadow_L_max"]
    )
    checks["shadow_cleanliness"] = {
        "pass": bool(shadow_ok),
        "value": {
            "muddy_grey_frac": round(muddy_grey_frac, 4),
            "cyan_hue_frac": round(cyan_hue_frac, 4),
            "shadow_chroma": sh_c,
            "shadow_hue_deg": sh_h,
            "shadow_L": sh_L,
        },
        "target": "muddy<=0.15, cyan>=0.82, C*>=12, h in [188,242], L in [60,90]",
    }

    # Pillar 3: Silhouette & Surface Edge Sharpness
    edge_ok = (
        THRESHOLDS["sobel_L_p90_min"] <= edge_metrics["sobel_L_p90"] <= THRESHOLDS["sobel_L_p90_max"] and
        THRESHOLDS["sobel_lab_p90_min"] <= edge_metrics["sobel_lab_p90"] <= THRESHOLDS["sobel_lab_p90_max"] and
        edge_metrics["interior_sobel_lab_p50"] <= THRESHOLDS["interior_sobel_lab_p50_max"] and
        edge_metrics["boundary_to_interior_ratio"] >= THRESHOLDS["boundary_to_interior_ratio_min"]
    )
    checks["edge_sharpness"] = {
        "pass": bool(edge_ok),
        "value": {
            "sobel_L_p90": edge_metrics["sobel_L_p90"],
            "sobel_lab_p90": edge_metrics["sobel_lab_p90"],
            "interior_lab_p50": edge_metrics["interior_sobel_lab_p50"],
            "bnd_int_ratio": edge_metrics["boundary_to_interior_ratio"],
        },
        "target": "L_p90 in [0.035,0.150], Lab_p90 in [0.065,0.195], int_p50<=0.042, ratio>=2.60",
    }

    # Pillar 4: Multi-Scale Cauliflower Lobe Spectrum
    lobe_ok = (
        THRESHOLDS["fft_med_lobes_min"] <= fft_metrics["medium_lobes_8_24"] <= THRESHOLDS["fft_med_lobes_max"] and
        THRESHOLDS["fft_fine_cauliflower_min"] <= fft_metrics["fine_cauliflower_24_64"] <= THRESHOLDS["fft_fine_cauliflower_max"] and
        fft_metrics["hf_noise_160_512"] <= THRESHOLDS["fft_hf_noise_max"] and
        THRESHOLDS["fft_slope_beta_min"] <= fft_metrics["spectral_slope_beta"] <= THRESHOLDS["fft_slope_beta_max"] and
        lap_metrics["cauliflower_L2_L3_sum"] >= THRESHOLDS["lap_cauliflower_L2_L3_min"] and
        lap_metrics["L0_micro"] <= THRESHOLDS["lap_L0_micro_max"]
    )
    checks["lobe_spectrum"] = {
        "pass": bool(lobe_ok),
        "value": {
            "fft_med": fft_metrics["medium_lobes_8_24"],
            "fft_fine": fft_metrics["fine_cauliflower_24_64"],
            "fft_hf_noise": fft_metrics["hf_noise_160_512"],
            "fft_beta": fft_metrics["spectral_slope_beta"],
            "lap_L2_L3": lap_metrics["cauliflower_L2_L3_sum"],
            "lap_L0": lap_metrics["L0_micro"],
        },
        "target": "med[0.14,0.46], fine[0.075,0.25], hf<=0.085, beta[1.85,2.95], L2+L3>=0.20, L0<=0.14",
    }

    # Pillar 5: Multi-Strata Coverage (for hero/corridor views; diagnostic views like topdown/inside are informational)
    if view_role in ("hero", "corridor"):
        strata_ok = (
            THRESHOLDS["overall_cloud_pct_min"] <= strata["overall_cloud_pct"] <= THRESHOLDS["overall_cloud_pct_max"] and
            strata["overall_sky_pct"] >= THRESHOLDS["overall_sky_pct_min"] and
            strata["upper_sky_pct"] >= THRESHOLDS["upper_sky_pct_min"] and
            strata["mid_cloud_pct"] >= THRESHOLDS["mid_cloud_pct_min"] and
            strata["lower_cloud_pct"] >= THRESHOLDS["lower_cloud_pct_min"]
        )
    else:
        strata_ok = True  # Informational for interior/topdown/diagnostic cameras

    checks["strata_coverage"] = {
        "pass": bool(strata_ok),
        "informational": view_role not in ("hero", "corridor"),
        "value": {
            "cloud_pct": strata["overall_cloud_pct"],
            "sky_pct": strata["overall_sky_pct"],
            "upper_sky_pct": strata["upper_sky_pct"],
            "mid_cloud_pct": strata["mid_cloud_pct"],
            "lower_cloud_pct": strata["lower_cloud_pct"],
            "corridor_p90_pct": strata["mid_corridor_width_p90_pct"],
        },
        "target": "cloud[30,92]%, sky>=8%, upper_sky>=18%, mid_cloud>=30%, lower_cloud>=40%",
    }

    img_pass = all(c["pass"] for c in checks.values())

    return {
        "file": str(img_path),
        "name": img_path.name,
        "view_role": view_role,
        "resolution": [W, H],
        "pass": bool(img_pass),
        "checks": checks,
        "palette": palette_eval,
        "edge_sharpness": edge_metrics,
        "fft_lobe_spectrum": fft_metrics,
        "laplacian_pyramid": lap_metrics,
        "strata_coverage": strata,
    }


def evaluate_motion_sequence(frame_paths: List[Path]) -> Dict[str, Any]:
    """Evaluate optical flow volumetric stability & multi-strata parallax across ordered motion frames."""
    if len(frame_paths) < 2:
        return {"available": False, "pass": True, "reason": "fewer than 2 motion frames"}

    consistencies = []
    parallax_ratios = []
    zone_labs = {"cloud_sunlit_crest": [], "cloud_shadow_body": [], "sky_zenith": []}

    imgs = []
    for p in frame_paths:
        bgr = cv2.imread(str(p))
        if bgr is not None:
            imgs.append((p.name, bgr))

    if len(imgs) < 2:
        return {"available": False, "pass": True, "reason": "could not load >=2 motion frames"}

    sw = 640
    for i in range(len(imgs) - 1):
        _, bgr0 = imgs[i]
        _, bgr1 = imgs[i + 1]
        H, W = bgr0.shape[:2]
        sh = max(64, int(round(H * (sw / float(W)))))
        g0 = cv2.cvtColor(cv2.resize(bgr0, (sw, sh)), cv2.COLOR_BGR2GRAY)
        g1 = cv2.cvtColor(cv2.resize(bgr1, (sw, sh)), cv2.COLOR_BGR2GRAY)

        flow = cv2.calcOpticalFlowFarneback(g0, g1, None, 0.5, 3, 15, 3, 5, 1.2, 0)
        fx, fy = flow[..., 0], flow[..., 1]
        mag = np.hypot(fx, fy)

        yy, xx = np.mgrid[0:sh, 0:sw].astype(np.float32)
        warped = cv2.remap(g0, (xx - fx).astype(np.float32), (yy - fy).astype(np.float32),
                           cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        y0c, y1c = int(sh * 0.1), int(sh * 0.9)
        x0c, x1c = int(sw * 0.1), int(sw * 0.9)
        diff = np.abs(warped[y0c:y1c, x0c:x1c].astype(np.float32) - g1[y0c:y1c, x0c:x1c].astype(np.float32)) / 255.0
        consistencies.append(float(1.0 - np.mean(diff)))

        upper_m = float(np.median(mag[0:int(sh * 0.30), :]))
        lower_m = float(np.median(mag[int(sh * 0.70):, :]))
        edge_m = float(np.median(np.concatenate([
            mag[int(sh * 0.25):int(sh * 0.75), :int(sw * 0.22)].ravel(),
            mag[int(sh * 0.25):int(sh * 0.75), int(sw * 0.78):].ravel(),
        ])))
        fg_m = max(lower_m, edge_m)
        if upper_m > 0.05 or fg_m > 0.2:
            parallax_ratios.append(float(fg_m / (upper_m + 0.05)))

    # Temporal palette drift
    for _, bgr in imgs:
        rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
        lab = rgb_u8_to_cielab_float(rgb)
        seg = segment_sky_and_cloud(rgb, lab)
        L = lab[..., 0]
        cm, sm = seg["cloud_mask"], seg["sky_mask"]
        y_grid = np.broadcast_to(np.linspace(0, 1, rgb.shape[0], dtype=np.float32)[:, None], rgb.shape[:2])
        if np.sum(sm & (y_grid < 0.28)) > 80:
            zone_labs["sky_zenith"].append(np.median(lab[sm & (y_grid < 0.28)], axis=0))
        if np.sum(cm & (L > 90)) > 80:
            zone_labs["cloud_sunlit_crest"].append(np.median(lab[cm & (L > 90)], axis=0))
        if np.sum(cm & (L < 86) & (L > 45)) > 80:
            zone_labs["cloud_shadow_body"].append(np.median(lab[cm & (L < 86) & (L > 45)], axis=0))

    drifts = []
    for z, arr in zone_labs.items():
        if len(arr) >= 2:
            a_np = np.array(arr)
            med = np.median(a_np, axis=0)
            drifts.append(float(np.mean(np.linalg.norm(a_np - med, axis=1))))

    mean_cons = round(float(np.mean(consistencies)), 4) if consistencies else 0.0
    max_parallax = round(float(np.max(parallax_ratios)), 2) if parallax_ratios else 0.0
    mean_drift = round(float(np.mean(drifts)), 2) if drifts else 0.0

    motion_pass = (
        mean_cons >= THRESHOLDS["motion_warp_consistency_min"] and
        mean_drift <= THRESHOLDS["motion_temporal_palette_deltaE_max"] and
        (max_parallax >= THRESHOLDS["motion_parallax_ratio_min"] if parallax_ratios else True)
    )

    return {
        "available": True,
        "frame_count": len(imgs),
        "pass": bool(motion_pass),
        "volumetric_warp_consistency_mean": mean_cons,
        "max_strata_parallax_ratio": max_parallax,
        "temporal_palette_deltaE_mean": mean_drift,
        "target": f"warp>={THRESHOLDS['motion_warp_consistency_min']}, parallax>={THRESHOLDS['motion_parallax_ratio_min']}x, drift<={THRESHOLDS['motion_temporal_palette_deltaE_max']} dE",
    }


def _find_key(data: Dict[str, Any], candidates: List[str]) -> Optional[Any]:
    """Recursively search JSON dict for any of candidate keys (case-insensitive)."""
    lower_cands = {c.lower() for c in candidates}
    stack = [data]
    while stack:
        cur = stack.pop(0)
        if isinstance(cur, dict):
            for k, v in cur.items():
                if k.lower() in lower_cands and not isinstance(v, (dict, list)):
                    return v
            for v in cur.values():
                if isinstance(v, dict):
                    stack.append(v)
    return None


def evaluate_telemetry(telemetry_path: Path) -> Dict[str, Any]:
    with open(telemetry_path, "r", encoding="utf-8") as f:
        data = json.load(f)

    checks = {}

    fps = _find_key(data, ["fps", "averageFps", "avgFps", "meanFps"])
    frame_ms = _find_key(data, ["frameTimeMs", "avgFrameTimeMs", "meanFrameTimeMs", "totalFrameMs"])
    if fps is None and frame_ms is not None and float(frame_ms) > 0:
        fps = 1000.0 / float(frame_ms)
    if frame_ms is None and fps is not None and float(fps) > 0:
        frame_ms = 1000.0 / float(fps)

    if fps is not None:
        fps_f = round(float(fps), 2)
        checks["fps"] = {
            "pass": bool(fps_f >= THRESHOLDS["fps_min"]),
            "value": fps_f,
            "target": f">= {THRESHOLDS['fps_min']} FPS",
        }

    cloud_ms = _find_key(data, ["cloudPassMs", "cloudRenderMs", "cumulusPassMs", "gpuCloudMs"])
    if cloud_ms is not None:
        cm_f = round(float(cloud_ms), 3)
        checks["cloud_pass_ms"] = {
            "pass": bool(cm_f <= THRESHOLDS["cloud_pass_ms_max"]),
            "value": cm_f,
            "target": f"<= {THRESHOLDS['cloud_pass_ms_max']} ms",
        }

    draws = _find_key(data, ["cloudDrawCalls", "drawCalls", "totalCloudDrawCalls", "batches"])
    if draws is not None:
        d_i = int(round(float(draws)))
        checks["cloud_draw_calls"] = {
            "pass": bool(d_i <= THRESHOLDS["cloud_draw_calls_max"]),
            "value": d_i,
            "target": f"<= {THRESHOLDS['cloud_draw_calls_max']}",
        }

    clark_r = _find_key(data, ["clarkEvansR", "clark_evans_r", "nearestNeighborR", "spacingIndexR"])
    if clark_r is not None:
        r_f = round(float(clark_r), 3)
        checks["clark_evans_R"] = {
            "pass": bool(THRESHOLDS["clark_evans_R_min"] <= r_f <= THRESHOLDS["clark_evans_R_max"]),
            "value": r_f,
            "target": f"[{THRESHOLDS['clark_evans_R_min']}, {THRESHOLDS['clark_evans_R_max']}]",
        }

    clearance = _find_key(data, ["minCorridorClearanceMeters", "corridorClearanceMeters", "corridorClearance", "minCorridorClearance"])
    if clearance is not None:
        cl_f = round(float(clearance), 2)
        checks["corridor_clearance_m"] = {
            "pass": bool(cl_f >= THRESHOLDS["corridor_clearance_m_min"]),
            "value": cl_f,
            "target": f">= {THRESHOLDS['corridor_clearance_m_min']} m",
        }

    hero_c = _find_key(data, ["heroCount", "lod0Count", "lodHeroCount"])
    mid_c = _find_key(data, ["midCount", "lod1Count", "lodMidCount"])
    far_c = _find_key(data, ["farCount", "impostorCount", "lod2Count", "lodFarCount"])
    if any(x is not None for x in (hero_c, mid_c, far_c)):
        active_tiers = sum(1 for x in (hero_c, mid_c, far_c) if x is not None and int(x) > 0)
        checks["lod_tiering"] = {
            "pass": bool(active_tiers >= 2),
            "value": {"hero": hero_c, "mid": mid_c, "far": far_c},
            "target": ">= 2 active LOD tiers",
        }

    all_pass = all(c["pass"] for c in checks.values()) if checks else False
    return {
        "available": True,
        "path": str(telemetry_path),
        "pass": bool(all_pass),
        "checks": checks,
    }


def classify_view_role(path: Path) -> str:
    n = path.stem.lower()
    if any(k in n for k in ["topdown", "top_down", "overhead", "map", "inside", "interior", "flythrough_inside", "debug", "wire"]):
        return "diagnostic"
    if any(k in n for k in ["motion", "flight_seq", "seq_", "video_frame"]):
        return "motion"
    return "hero"


def render_markdown(report: Dict[str, Any]) -> str:
    lines = []
    status_badge = "PASS" if report["overall_pass"] else "FAIL"
    lines.append(f"# ClouDream Objective Verification Scorecard — **{status_badge}**\n")
    lines.append(f"- **Input:** `{report['input']}`")
    lines.append(f"- **Images Evaluated:** `{len(report['images'])}` (Hero/Primary: `{report['summary']['hero_count']}`, Passed: `{report['summary']['hero_passed']}/{report['summary']['hero_count']}`)")
    if report["motion"]["available"]:
        lines.append(f"- **Motion Sequence:** `{'PASS' if report['motion']['pass'] else 'FAIL'}` ({report['motion']['frame_count']} frames, warp={report['motion']['volumetric_warp_consistency_mean']}, parallax={report['motion']['max_strata_parallax_ratio']}x, drift={report['motion']['temporal_palette_deltaE_mean']} dE)")
    if report["telemetry"]["available"]:
        lines.append(f"- **Telemetry Audit:** `{'PASS' if report['telemetry']['pass'] else 'FAIL'}` (`{report['telemetry']['path']}`)")
    lines.append("")

    lines.append("## Per-Image Scorecard\n")
    lines.append("| Image | Role | Result | Palette ΔE | Shadow Clean | Edge Sharpness | Lobe Spectrum | Strata |")
    lines.append("| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |")
    for im in report["images"]:
        c = im["checks"]
        def icon(k):
            chk = c[k]
            if chk.get("informational"):
                return "INFO"
            return "PASS" if chk["pass"] else "**FAIL**"
        lines.append(
            f"| `{im['name']}` | {im['view_role']} | {'PASS' if im['pass'] else '**FAIL**'} | "
            f"{icon('palette_deltaE')} ({c['palette_deltaE']['value']}) | "
            f"{icon('shadow_cleanliness')} (mud={c['shadow_cleanliness']['value']['muddy_grey_frac']}, C*={c['shadow_cleanliness']['value']['shadow_chroma']}) | "
            f"{icon('edge_sharpness')} (L90={c['edge_sharpness']['value']['sobel_L_p90']}, r={c['edge_sharpness']['value']['bnd_int_ratio']}x) | "
            f"{icon('lobe_spectrum')} (fine={c['lobe_spectrum']['value']['fft_fine']}, hf={c['lobe_spectrum']['value']['fft_hf_noise']}) | "
            f"{icon('strata_coverage')} (cld={c['strata_coverage']['value']['cloud_pct']}%) |"
        )
    lines.append("")

    # Detailed failure diagnostics
    failures = []
    for im in report["images"]:
        for k, chk in im["checks"].items():
            if not chk["pass"]:
                failures.append(f"- `{im['name']}` -> **{k}**: got `{chk['value']}`, target `{chk['target']}`")
    if report["motion"]["available"] and not report["motion"]["pass"]:
        failures.append(f"- `motion_sequence`: warp=`{report['motion']['volumetric_warp_consistency_mean']}`, parallax=`{report['motion']['max_strata_parallax_ratio']}x`, drift=`{report['motion']['temporal_palette_deltaE_mean']}` (target: `{report['motion']['target']}`)")
    if report["telemetry"]["available"]:
        for k, chk in report["telemetry"]["checks"].items():
            if not chk["pass"]:
                failures.append(f"- `telemetry` -> **{k}**: got `{chk['value']}`, target `{chk['target']}`")

    if failures:
        lines.append("## Failed Checks (Actionable Fixes Required)\n")
        lines.extend(failures)
        lines.append("")
    else:
        lines.append("## All Objective Gates Passed!\n")

    if report["telemetry"]["available"]:
        lines.append("## Telemetry Breakdown\n")
        lines.append("| Metric | Status | Measured | Target |")
        lines.append("| :--- | :---: | :---: | :---: |")
        for k, chk in report["telemetry"]["checks"].items():
            lines.append(f"| `{k}` | {'PASS' if chk['pass'] else '**FAIL**'} | `{chk['value']}` | `{chk['target']}` |")
        lines.append("")

    return "\n".join(lines)


def main():
    parser = argparse.ArgumentParser(description="ClouDream Objective Render & Telemetry Verifier")
    parser.add_argument("input", type=Path, help="Path to a single PNG/JPG capture or a directory of captures")
    parser.add_argument("--telemetry", type=Path, default=None, help="Optional path to telemetry.json")
    parser.add_argument("--motion-dir", type=Path, default=None, help="Optional directory containing ordered motion sequence PNGs")
    parser.add_argument("--out-json", type=Path, default=None, help="Optional path to write JSON scorecard")
    parser.add_argument("--out-md", type=Path, default=None, help="Optional path to write Markdown scorecard")
    args = parser.parse_args()

    inp = args.input
    if not inp.exists():
        print(f"ERROR: Input not found: {inp}", file=sys.stderr)
        sys.exit(2)

    exts = {".png", ".jpg", ".jpeg"}
    image_paths: List[Path] = []
    if inp.is_file():
        image_paths = [inp]
    else:
        image_paths = sorted([p for p in inp.iterdir() if p.is_file() and p.suffix.lower() in exts])

    if not image_paths:
        print(f"ERROR: No PNG/JPG images found at {inp}", file=sys.stderr)
        sys.exit(2)

    # Auto-detect telemetry.json inside input dir if not explicitly specified
    telemetry_path = args.telemetry
    if telemetry_path is None and inp.is_dir():
        cand = inp / "telemetry.json"
        if cand.exists():
            telemetry_path = cand

    # Evaluate each image
    img_results = []
    motion_candidates = []
    for p in image_paths:
        role = classify_view_role(p)
        res = evaluate_single_image(p, view_role=role)
        img_results.append(res)
        if role == "motion":
            motion_candidates.append(p)

    # Motion sequence evaluation
    if args.motion_dir and args.motion_dir.exists():
        motion_frames = sorted([p for p in args.motion_dir.iterdir() if p.is_file() and p.suffix.lower() in exts])
        motion_res = evaluate_motion_sequence(motion_frames)
    elif len(motion_candidates) >= 2:
        motion_res = evaluate_motion_sequence(sorted(motion_candidates))
    else:
        motion_res = {"available": False, "pass": True}

    # Telemetry evaluation
    if telemetry_path and telemetry_path.exists():
        tel_res = evaluate_telemetry(telemetry_path)
    else:
        tel_res = {"available": False, "pass": True}

    hero_imgs = [r for r in img_results if r["view_role"] == "hero"]
    eval_pool = hero_imgs if hero_imgs else img_results
    hero_passed = sum(1 for r in eval_pool if r["pass"])

    # Overall pass: all primary/hero images pass (or >= 80% for large multi-frame batches >= 5 frames),
    # plus motion & telemetry pass when available.
    if len(eval_pool) >= 5:
        visual_pass = (hero_passed / float(len(eval_pool))) >= 0.80
    else:
        visual_pass = (hero_passed == len(eval_pool))

    overall_pass = bool(visual_pass and motion_res["pass"] and tel_res["pass"])

    report = {
        "input": str(inp),
        "overall_pass": overall_pass,
        "summary": {
            "total_images": len(img_results),
            "hero_count": len(eval_pool),
            "hero_passed": hero_passed,
            "visual_pass": visual_pass,
            "motion_pass": motion_res["pass"],
            "telemetry_pass": tel_res["pass"],
        },
        "motion": motion_res,
        "telemetry": tel_res,
        "images": img_results,
    }

    md = render_markdown(report)

    if args.out_json:
        args.out_json.parent.mkdir(parents=True, exist_ok=True)
        with open(args.out_json, "w", encoding="utf-8") as f:
            json.dump(report, f, indent=2)
    if args.out_md:
        args.out_md.parent.mkdir(parents=True, exist_ok=True)
        with open(args.out_md, "w", encoding="utf-8") as f:
            f.write(md)

    print(md)
    sys.exit(0 if overall_pass else 1)


if __name__ == "__main__":
    main()
