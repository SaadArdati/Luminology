// The floor. It draws a thin line on every tile border and a brighter line on every chunk
// border. So you can see a mob stand between tiles. fwidth keeps the lines one pixel wide at
// any zoom. The lines fade out when the tiles get only a few pixels wide, before they turn
// into noise.
shader_type spatial;

uniform vec3 floor_color : source_color = vec3(0.10, 0.11, 0.13);
uniform vec3 tile_color : source_color = vec3(0.22, 0.24, 0.28);
uniform vec3 chunk_color : source_color = vec3(0.36, 0.42, 0.52);

varying vec3 world_position;

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// 1 on a line every size units, 0 away from it.
float lines(vec2 position, float size) {
	vec2 scaled = position / size;
	vec2 distance_to_line = abs(fract(scaled - 0.5) - 0.5) / fwidth(scaled);
	return 1.0 - min(min(distance_to_line.x, distance_to_line.y), 1.0);
}

void fragment() {
	// How many tiles one pixel covers. At 0.25 or more, the tile lines are gone.
	float tiles_per_pixel = length(fwidth(world_position.xz));
	float tile_fade = clamp(1.0 - tiles_per_pixel * 4.0, 0.0, 1.0);
	float chunk_fade = clamp(1.0 - tiles_per_pixel / 4.0, 0.0, 1.0);
	vec3 color = mix(floor_color, tile_color, lines(world_position.xz, 1.0) * tile_fade);
	color = mix(color, chunk_color, lines(world_position.xz, 16.0) * chunk_fade);
	ALBEDO = color;
	ROUGHNESS = 0.95;
}
