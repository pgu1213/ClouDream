"""Shared bitmap sampling and coherent overpaint, independent of any cloud geometry."""

import numpy as np
from scipy import ndimage
from PIL import Image


def read_stamp(path):
    """Bandlimit only the numerical sampling copy of the actual generated RGBA brush."""
    image = np.asarray(Image.open(path).convert('RGBA'), dtype=np.float32) / 255
    field = image[..., 3] * (.8 + .2 * image[..., :3].mean(axis=-1))
    return ndimage.zoom(ndimage.gaussian_filter(field, .7), 256 / max(field.shape), order=1)


def paint(query, normal, visibility, frame, stamp, k, support, strength):
    """Apply fixed-priority tangent footprints with no cloud ID, camera, or screen-space input."""
    _, ids = frame['tree'].query(query, k=k, workers=4)
    ids = np.take_along_axis(ids, np.argsort(frame['priority'][ids], axis=-1), axis=-1)
    delta = query[:, None, :] - frame['centers'][ids]
    du = np.sum(delta * frame['u'][ids], axis=-1) / frame['length'][ids]
    dv = np.sum(delta * frame['v'][ids], axis=-1) / frame['width'][ids]
    dn = np.sum(delta * frame['n'][ids], axis=-1) / support
    coordinates = np.stack([(.5 + dv * .5) * (stamp.shape[0] - 1), (.5 + du * .5) * (stamp.shape[1] - 1)])
    masks = ndimage.map_coordinates(stamp, coordinates, order=1, mode='constant', cval=0)
    masks = np.minimum(masks ** 2 * np.exp(-dn * dn * 2) * strength, strength)
    for stroke in range(k):
        alpha = masks[:, stroke, None]
        target = ids[:, stroke]
        normal = normal * (1 - alpha) + frame['target_n'][target] * alpha
        visibility = visibility * (1 - alpha) + frame['target_v'][target] * alpha
    normal /= np.maximum(np.linalg.norm(normal, axis=-1, keepdims=True), 1e-7)
    return normal, visibility
