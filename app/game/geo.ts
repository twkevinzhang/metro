const KX = 111320 * Math.cos((25.05 * Math.PI) / 180);
const KY = 110540;

export function toXY(lon: number, lat: number): [number, number] {
  return [lon * KX, lat * KY];
}

export function distM(
  aLon: number,
  aLat: number,
  bLon: number,
  bLat: number
): number {
  const dx = (aLon - bLon) * KX;
  const dy = (aLat - bLat) * KY;
  return Math.sqrt(dx * dx + dy * dy);
}

export function fromXY(p: [number, number]): [number, number] {
  return [p[0] / KX, p[1] / KY];
}
