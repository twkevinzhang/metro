import { TRIPS_PER_PERSON } from './systems';
import type { DemandPoint, Zone } from './types';

/**
 * 需求點（高鐵、台鐵、機場、港口）以等效人口與等效就業加入模型。
 * 模型的 B 向為 A 向的轉置，故單向各取 pax / 4，總進出量才會等於 pax。
 */
export function withDemandPoints(zones: Zone[], demand: DemandPoint[]): Zone[] {
  const totalPop = zones.reduce((a, z) => a + z.pop, 0);
  const totalJobs = zones.reduce((a, z) => a + z.jobs, 0) || 1;
  const tripsPerJob = (TRIPS_PER_PERSON * totalPop) / totalJobs;
  return [
    ...zones,
    ...demand.map(d => ({
      name: d.name,
      district: '交通節點',
      lon: d.lon,
      lat: d.lat,
      pop: d.pax / 4 / TRIPS_PER_PERSON,
      jobs: d.pax / 4 / tripsPerJob
    }))
  ];
}
