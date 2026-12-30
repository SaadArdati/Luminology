// One MultiMesh instance draws one straight segment of a laser beam.
// The instance transform holds the segment. Its origin is the start point and its X axis is
// the vector from the start point to the end point.
// INSTANCE_CUSTOM holds (age in seconds, beam distance at the start point, seed, flags).
// Flag 1 marks the first segment of a beam and flag 2 marks the last one.
shader_type spatial;
// TODO: fog_disabled stops fog from filling the whole quad, but far beams ignore fog too.
// Fade the light by distance here if the game gets fog.
render_mode unshaded, blend_add, depth_draw_never, depth_test_disabled, cull_disabled,
	skip_vertex_transform, fog_disabled, shadows_disabled;

uniform vec3 color : source_color = vec3(1.0, 0.15, 0.06);
uniform float width = 1.0;
uniform float lifetime = 0.35;

// Radii are in meters. Energies multiply HDR light, and light above 1 feeds the glow.
uniform float core_radius = 0.035;
uniform float core_energy = 16.0;
uniform float glow_radius = 0.14;
uniform float glow_energy = 1.5;
uniform float halo_radius = 0.7;
uniform float halo_energy = 0.4;
uniform float impact_radius = 1.1;
uniform float impact_energy = 3.0;
uniform float muzzle_radius = 0.5;
uniform float muzzle_energy = 2.5;
uniform float soft_depth = 0.1;

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

varying flat vec3 v_start;
varying flat vec3 v_end;
varying flat vec4 v_custom;
varying flat float v_energy;
varying flat float v_width;

bool is_ortho(mat4 projection)
{
	return projection[3][3] > 0.5;
}

// Direction of the view ray through a view space point.
vec3 ray_dir(vec3 point, bool ortho)
{
	return ortho ? vec3(0.0, 0.0, -1.0) : normalize(point);
}

void vertex()
{
	// Envelope over the lifetime. A short flash makes the beam hot and wide when it fires.
	// Then it holds and fades out, and it gets thinner while it fades.
	float age = INSTANCE_CUSTOM.x;
	float flash = exp(-age * 25.0);
	float fade = 1.0 - smoothstep(0.25, 1.0, age / lifetime);
	v_energy = fade * (1.0 + 2.0 * flash);
	v_width = width * mix(0.3, 1.0, fade) * (1.0 + 0.8 * flash);
	v_custom = INSTANCE_CUSTOM;

	bool ortho = is_ortho(PROJECTION_MATRIX);
	vec3 start = (MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec3 axis = (MODELVIEW_MATRIX * vec4(1.0, 0.0, 0.0, 0.0)).xyz;
	v_start = start;
	v_end = start + axis;

	// The quad spreads along the normal of the plane that holds the camera and the segment.
	// So it always faces the camera, but it stays on the segment axis.
	vec3 normal = cross(axis, ortho ? vec3(0.0, 0.0, -1.0) : start);
	vec3 side = dot(normal, normal) > 1e-12 ? normalize(normal) : vec3(1.0, 0.0, 0.0);

	// Each end grows out by its radius, square to the view ray. So the end caps stay round,
	// even when the camera looks down the segment.
	bool at_end = UV.y > 0.5;
	vec3 point = at_end ? v_end : start;
	vec3 look = ray_dir(point, ortho);
	vec3 outward = normalize(cross(look, side)) * (at_end ? 1.0 : -1.0);

	int flags = int(INSTANCE_CUSTOM.w + 0.5);
	float flare = 0.0;
	if (at_end && (flags & 2) != 0)
	{
		flare = impact_radius * width;
	}
	if (!at_end && (flags & 1) != 0)
	{
		flare = muzzle_radius * width;
	}
	float radius = max(halo_radius * v_width, flare);

	// From close by, a glow tube looks wider than its radius, so the quad grows to cover the
	// true outline. h is the distance from the camera to the segment line.
	// TODO: The growth stops at 2x. So a camera inside the glow of a beam can see the quad
	// edges, and a beam end behind the camera breaks the quad. Neither happens at RTS range.
	float h = length(normal) / max(length(axis), 1e-4);
	radius *= ortho ? 1.0 : clamp(h / sqrt(max(h * h - radius * radius, 1e-6)), 1.0, 2.0);

	VERTEX = point + (UV.x * 2.0 - 1.0) * radius * side + radius * outward;
}

// View space depth of the scene at a screen position.
float scene_z(sampler2D depth, vec2 uv, mat4 inv_projection)
{
	vec4 view = inv_projection * vec4(uv * 2.0 - 1.0, texture(depth, uv).x, 1.0);
	return view.z / view.w;
}

// 1 when nothing in the scene hides a flare center, 0 when it is hidden.
// It tests the center only, like a lens flare, so the whole flare shows on a wall it hits.
float flare_visibility(vec3 center, float radius, mat4 projection, mat4 inv_projection,
	sampler2D depth)
{
	vec4 clip = projection * vec4(center, 1.0);
	float scene = scene_z(depth, clip.xy / clip.w * 0.5 + 0.5, inv_projection);
	return clamp((center.z - scene) / (0.5 * radius) + 1.0, 0.0, 1.0);
}

// Offset from the ray (origin, dir) to a point, measured square to the ray.
vec3 ray_offset(vec3 point, vec3 origin, vec3 dir)
{
	vec3 to_point = point - origin;
	return to_point - dir * dot(to_point, dir);
}

// Cheap 1D value noise.
float hash(float n)
{
	return fract(sin(n) * 43758.5453);
}

float noise(float x)
{
	float cell = floor(x);
	float f = fract(x);
	return mix(hash(cell), hash(cell + 1.0), f * f * (3.0 - 2.0 * f));
}

// Light of a round flare with a hot center and a faint four point star.
vec3 flare_light(vec3 offset, float radius, float pixel, vec3 hot)
{
	float d = length(offset) / radius;
	float body = pow(max(1.0 - d, 0.0), 3.0);
	float center = exp(-d * d * 150.0);
	float thickness = max(0.012 * radius, pixel);
	float star = (exp(-abs(offset.y) / thickness) + 0.5 * exp(-abs(offset.x) / thickness))
		* pow(max(1.0 - d, 0.0), 2.0);
	return color * body + hot * (4.0 * center + 0.6 * star);
}

void fragment()
{
	bool ortho = is_ortho(PROJECTION_MATRIX);
	// Every point of the quad is on its pixel's view ray, so the quad only picks the pixels.
	// The light comes from the true 3D distance between that ray and the segment.
	vec3 origin = VERTEX;
	vec3 dir = ray_dir(VERTEX, ortho);
	vec3 axis = v_end - v_start;
	vec3 to_start = v_start - origin;
	float axis_dot = dot(axis, axis);
	float axis_dir = dot(axis, dir);
	// Closest point on the segment, from the closest approach of two lines, clamped.
	float denom = axis_dot - axis_dir * axis_dir;
	float t = denom > 1e-8
		? clamp((axis_dir * dot(dir, to_start) - dot(axis, to_start)) / denom, 0.0, 1.0)
		: 0.5;
	vec3 closest = v_start + t * axis;
	float d = length(ray_offset(closest, origin, dir));

	// World size of one pixel at this depth. Thin parts never get thinner than one pixel,
	// they get dimmer instead, so far beams do not shimmer.
	float view_depth = ortho ? 1.0 : -VERTEX.z;
	float pixel = view_depth * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y);

	float age = v_custom.x;
	float seed = v_custom.z * 100.0;
	float along = v_custom.y + t * sqrt(axis_dot);
	// Two noise layers move from the source to the target, so energy seems to flow.
	float flow = 0.6 * noise(along * 1.3 - age * 30.0 + seed)
		+ 0.4 * noise(along * 5.0 - age * 70.0 + seed);
	float shimmer = 0.6 + 0.8 * flow;

	float core_r = core_radius * v_width;
	float core_px = max(core_r, pixel);
	float core = exp(-d * d / (core_px * core_px)) * core_r / core_px;
	float glow_r = max(glow_radius * v_width * (0.8 + 0.4 * flow), pixel);
	float glow = exp(-d * d / (glow_r * glow_r));
	float halo = pow(max(1.0 - d / (halo_radius * v_width), 0.0), 3.0);

	vec3 hot = mix(color, vec3(1.0), 0.25);
	// The depth test happens here, not in hardware, because the quad is not where the light
	// is. The beam hides behind surfaces and fades softly where its axis meets one.
	float scene = scene_z(depth_texture, SCREEN_UV, INV_PROJECTION_MATRIX);
	float soft = clamp((closest.z - scene) / soft_depth, 0.0, 1.0);
	vec3 light = (hot * core * core_energy
		+ color * (glow * glow_energy + halo * halo_energy) * shimmer) * soft;

	int flags = int(v_custom.w + 0.5);
	float flicker = 0.8 + 0.4 * noise(age * 40.0 + seed);
	if ((flags & 2) != 0)
	{
		float radius = impact_radius * width;
		light += impact_energy * flicker
			* flare_light(ray_offset(v_end, origin, dir), radius, pixel, hot)
			* flare_visibility(v_end, radius, PROJECTION_MATRIX, INV_PROJECTION_MATRIX,
				depth_texture);
	}
	if ((flags & 1) != 0)
	{
		float radius = muzzle_radius * width;
		light += muzzle_energy * flicker
			* flare_light(ray_offset(v_start, origin, dir), radius, pixel, hot)
			* flare_visibility(v_start, radius, PROJECTION_MATRIX, INV_PROJECTION_MATRIX,
				depth_texture);
	}

	ALBEDO = light * v_energy;
}
