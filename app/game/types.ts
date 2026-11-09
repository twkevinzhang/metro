export type SystemId = 'heavy' | 'medium';

export type Station = { id: number; lon: number; lat: number };

export type Line = {
  id: number;
  name: string;
  color: string;
  system: SystemId;
  stationIds: number[];
  trains: number;
};

export type Zone = {
  name: string;
  district: string;
  lon: number;
  lat: number;
  pop: number;
  jobs: number;
};

export type SegmentLoad = {
  from: number;
  to: number;
  fwdA: number;
  bwdA: number;
};

export type LineResult = {
  lineId: number;
  lengthKm: number;
  roundTripMin: number;
  headwayMin: number;
  capPerHour: number;
  segments: SegmentLoad[];
  dailyRiders: number;
};

export type SimResult = {
  lines: LineResult[];
  stationEntries: Record<number, number>;
  totalTrips: number;
  transitTrips: number;
};

export type DemandKind = 'hsr' | 'tra' | 'air' | 'port';

export type DemandPoint = {
  name: string;
  kind: DemandKind;
  lon: number;
  lat: number;
  pax: number;
};

export type Labels = {
  districts: { n: string; lon: number; lat: number; pop: number }[];
  places: { n: string; lon: number; lat: number }[];
  pois: {
    n: string;
    lon: number;
    lat: number;
    k: 'park' | 'museum' | 'sight';
    r: 1 | 2;
  }[];
};

export type GameData = {
  bbox: [number, number, number, number];
  labels: Labels;
  zones: Zone[];
  demand: DemandPoint[];
  center: [number, number];
  attribution: string;
};
