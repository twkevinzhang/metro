import {
  index,
  layout,
  route,
  type RouteConfig
} from '@react-router/dev/routes';

/** 首頁與 /save/:id 共用同一個版面，地圖不會因換頁重建，開場鏡頭動畫才接得上 */
export default [
  layout('routes/game.tsx', [
    index('routes/blank.tsx', { id: 'home' }),
    route('save/:id', 'routes/blank.tsx', { id: 'save' })
  ])
] satisfies RouteConfig;
