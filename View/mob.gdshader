// Draws mobs smoothly between ticks. The sim moves a mob 64 times a second, but the screen can
// draw 120 frames a second. Each instance carries where the mob is now, in its transform, and
// where it was one tick before, in INSTANCE_CUSTOM. The vertex shader draws it between the
// two, by sim_alpha, the part of a tick that has passed since the latest one. So the CPU
// sends positions once a tick, and the GPU does the rest. Shadows run the same vertex
// shader, so they move smoothly too.
shader_type spatial;

// Set by WorldView every frame. 0 draws the previous tick and 1 the latest.
global uniform float sim_alpha;

// Multiplies the vertex colors. A mesh without vertex colors shows the tint alone.
uniform vec3 tint : source_color = vec3(1.0);

// Replaces the parts of a model that have vertex alpha 0.
uniform vec3 team_color : source_color = vec3(0.72, 0.2, 0.16);

// Above 0, the mob lights itself, like a selection ring.
uniform float glow = 0.0;

varying vec3 base_color;

void vertex() {
	vec3 latest = MODEL_MATRIX[3].xyz;
	vec3 previous = INSTANCE_CUSTOM.xyz;
	vec3 back = (previous - latest) * (1.0 - sim_alpha);

	// VERTEX is in the space of the instance, which is scaled. So the move back in the world
	// goes through the inverse of the scale first.
	VERTEX += inverse(mat3(MODEL_MATRIX)) * back;
	base_color = COLOR.a < 0.5 ? team_color : COLOR.rgb * tint;
}

void fragment() {
	ALBEDO = base_color;
	EMISSION = base_color * glow;
	ROUGHNESS = 0.75;
}
