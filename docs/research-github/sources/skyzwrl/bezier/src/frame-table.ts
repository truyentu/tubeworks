import type { Curve } from "./curve";

const EPSILON = 1e-9;

export interface FrameTableOptions {
	readonly samples?: number;
	readonly up?: Vector3;
	readonly closed?: boolean;
}

function perpendicular(vector: Vector3, axis: Vector3): Vector3 {
	const projected = vector.sub(axis.mul(vector.Dot(axis)));
	if (projected.Magnitude > EPSILON) {
		return projected.Unit;
	}
	const fallback = math.abs(axis.X) < 0.9 ? Vector3.xAxis : Vector3.zAxis;
	return fallback.sub(axis.mul(fallback.Dot(axis))).Unit;
}

function rotate(vector: Vector3, axis: Vector3, angle: number): Vector3 {
	const cos = math.cos(angle);
	const sin = math.sin(angle);
	return vector
		.mul(cos)
		.add(axis.Cross(vector).mul(sin))
		.add(axis.mul(axis.Dot(vector) * (1 - cos)));
}

// rotation-minimising frames. a lookAt with a fixed up vector flips as the curve passes vertical, and
// frenet frames spin around inflections, neither of which you want on a camera rail or a coaster
export class FrameTable {
	private readonly samples: number;
	private readonly ups: Vector3[] = [];

	public constructor(
		private readonly curve: Curve,
		options: FrameTableOptions = {},
	) {
		const samples = options.samples ?? curve.segmentCount() * 32;
		this.samples = samples;

		const positions: Vector3[] = [];
		const tangents: Vector3[] = [];
		for (let i = 0; i <= samples; i++) {
			positions.push(curve.position(i / samples));
			tangents.push(curve.tangent(i / samples));
		}

		this.ups.push(perpendicular(options.up ?? Vector3.yAxis, tangents[0]));

		// double reflection method (wang et al. 2008): reflect the previous frame across the plane halfway
		// between the two sample points, then across the plane that lines its tangent up with the next one
		for (let i = 0; i < samples; i++) {
			const up = this.ups[i];
			const step = positions[i + 1].sub(positions[i]);
			const stepSquared = step.Dot(step);
			if (stepSquared < EPSILON) {
				this.ups.push(perpendicular(up, tangents[i + 1]));
				continue;
			}

			const reflectedUp = up.sub(step.mul((2 / stepSquared) * step.Dot(up)));
			const reflectedTangent = tangents[i].sub(step.mul((2 / stepSquared) * step.Dot(tangents[i])));
			const correction = tangents[i + 1].sub(reflectedTangent);
			const correctionSquared = correction.Dot(correction);
			const nextUp =
				correctionSquared < EPSILON
					? reflectedUp
					: reflectedUp.sub(correction.mul((2 / correctionSquared) * correction.Dot(reflectedUp)));
			this.ups.push(perpendicular(nextUp, tangents[i + 1]));
		}

		if (options.closed) {
			this.closeLoop(tangents);
		}
	}

	public upAt(t: number): Vector3 {
		return this.blendedUp(t, this.curve.tangent(t));
	}

	public cframeAt(t: number): CFrame {
		const tangent = this.curve.tangent(t);
		const up = this.blendedUp(t, tangent);
		return CFrame.fromMatrix(this.curve.position(t), tangent.Cross(up), up);
	}

	private blendedUp(t: number, tangent: Vector3): Vector3 {
		const scaled = math.clamp(t, 0, 1) * this.samples;
		const index = math.min(math.floor(scaled), this.samples - 1);
		return perpendicular(this.ups[index].Lerp(this.ups[index + 1], scaled - index), tangent);
	}

	// on a closed curve that isn't flat the frames come back around twisted relative to where they
	// started. spreading that twist evenly over the loop makes the last frame meet the first
	private closeLoop(tangents: Vector3[]) {
		const last = this.samples;
		const from = this.ups[last];
		const to = this.ups[0];
		const twist = math.atan2(tangents[last].Dot(from.Cross(to)), from.Dot(to));
		for (let i = 1; i <= last; i++) {
			this.ups[i] = rotate(this.ups[i], tangents[i], twist * (i / last));
		}
	}
}
