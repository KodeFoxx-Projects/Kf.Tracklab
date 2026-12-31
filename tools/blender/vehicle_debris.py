"""Ballistic poses for original TrackLab parts in Blender's Z-up world."""

import numpy as np


def flight(points, pivot, velocity, angular_velocity, seconds):
    """Return world vertices at elapsed time from the release pose, before contact.

    Points and pivot are in metres. Velocity is the pivot's launch velocity in
    m/s. Angular velocity is a constant world-space axis vector in rad/s.
    """
    vertices = np.asarray(points, dtype=float)
    centre, speed, spin = (np.asarray(v, dtype=float) for v in (pivot, velocity, angular_velocity))
    if vertices.ndim != 2 or vertices.shape[1] != 3 or any(v.shape != (3,) for v in (centre, speed, spin)):
        raise ValueError("Expected N x 3 points and three-component world vectors")
    if not np.isfinite(seconds) or seconds < 0:
        raise ValueError("Elapsed time must be finite and nonnegative")

    rate = np.linalg.norm(spin)
    if rate and seconds:
        axis = spin / rate
        angle = rate * seconds
        # Rodrigues rotation in displacement form keeps small angles accurate.
        tangent = np.cross(axis, vertices - centre)
        vertices = (vertices + np.sin(angle) * tangent
                    + 2 * np.sin(angle / 2)**2 * np.cross(axis, tangent))

    displacement = speed * seconds
    displacement[2] -= 0.5 * 9.80665 * seconds**2
    return vertices + displacement
