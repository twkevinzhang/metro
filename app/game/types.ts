export type SystemId = 'heavy' | 'medium';

export type Station = {
  id: number;
  lon: number;
  lat: number;
  name: string;
};

/** 支線：自幹線上的接點站分出，stationIds 不含接點站 */
export type Branch = {
  id: number;
  fromStationId: number;
  stationIds: number[];
};

/**
 * 區間（營運型態）：沿幹線，或沿幹線到接點再轉入支線；
 * 只在 stops 中的站停靠，行駛範圍為第一個到最後一個停靠站。
 * stops 為 'all' 時停靠路徑上所有車站（主線使用，隨增刪站自動更新）。
 */
export type Service = {
  id: number;
  name: string;
  branchId: number | null;
  stops: number[] | 'all';
  /** 分配到的尖峰列車比例；主線（第一個區間）取剩餘比例 */
  share: number;
};

export type Line = {
  id: number;
  name: string;
  color: string;
  /** 編組節數；系統（高運量／中運量）由節數推得 */
  cars: number;
  system: SystemId;
  /** 幹線站序 */
  stationIds: number[];
  branches: Branch[];
  services: Service[];
  /** 尖峰列車數 */
  trains: number;
  /** 離峰列車數相對尖峰的比例 */
  offPeak: number;
  /** 支線與區間共用的流水號 */
  nextSubId: number;
};

export type Zone = {
  name: string;
  district: string;
  lon: number;
  lat: number;
  pop: number;
  jobs: number;
};

/** 實體軌道上相鄰兩站間的區段；fwd 為軌道站序方向 */
export type SegmentLoad = {
  from: number;
  to: number;
  fwdA: number;
  bwdA: number;
  /** 尖峰時通過此區段的每小時運能（各區間加總） */
  cap: number;
};

export type ServiceResult = {
  serviceId: number;
  trains: number;
  headwayMin: number;
  roundTripMin: number;
  dailyRiders: number;
};

export type LineResult = {
  lineId: number;
  lengthKm: number;
  /** 尖峰時最密集區段的班距 */
  headwayMin: number;
  offPeak: number;
  /** 全日列車公里（含離峰減班） */
  trainKm: number;
  segments: SegmentLoad[];
  services: ServiceResult[];
  dailyRiders: number;
  /** 使用此路線的站對站人次最多的前三組（單向每日人次） */
  od: OdPair[];
};

export type OdPair = { a: number; b: number; trips: number };

/** 在 at 站由 from 線換到 to 線的每日轉乘人次 */
export type TransferFlow = {
  from: number;
  to: number;
  at: number;
  trips: number;
};

export type SimResult = {
  lines: LineResult[];
  stationEntries: Record<number, number>;
  /** 每站每日各方向的上車人數：a 為住→工作向（早高峰為主），b 為返程向 */
  stationBoard: Record<number, { a: number; b: number }>;
  /** 每站每日轉乘人次（在該站下車再換車） */
  stationTransfers: Record<number, number>;
  /** 每站每日人次最多的前三個目的站（雙向合計） */
  stationOD: Record<number, { to: number; trips: number }[]>;
  /** 全網站對站人次最多的前十組 */
  odPairs: OdPair[];
  transferFlows: TransferFlow[];
  /** 至少換乘一次的每日人次、與平均每趟換乘等候（分鐘） */
  transferTrips: number;
  transferWaitMin: number;
  /** 車站步行範圍涵蓋的人口比例 */
  coverage: number;
  totalTrips: number;
  transitTrips: number;
  /** 模擬範圍內的總人口 */
  population: number;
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
  /** area：地區名（suburb／neighbourhood／quarter）；place：聚落與小地名 */
  places: {
    n: string;
    lon: number;
    lat: number;
    k: 'busy' | 'area' | 'place';
    /** 小地名等級：1 為 village，2 為 hamlet／locality；決定出現的縮放層級 */
    t?: 1 | 2;
  }[];
  pois: {
    n: string;
    lon: number;
    lat: number;
    k: 'park' | 'museum' | 'sight';
    r: 1 | 2;
  }[];
};

/** 行政區界；pop、jobs 為區內各里加總 */
export type District = {
  county: string;
  name: string;
  areaKm2: number;
  /** polygons[多邊形][環][點] = [lon, lat]；第一環為外環 */
  polygons: [number, number][][][];
  bbox: [number, number, number, number];
  pop: number;
  jobs: number;
};

export type GameData = {
  districts: District[];
  bbox: [number, number, number, number];
  labels: Labels;
  zones: Zone[];
  demand: DemandPoint[];
  center: [number, number];
  attribution: string;
};
