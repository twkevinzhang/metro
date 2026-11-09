/** 怪手（挖土機）圖示：履帶、駕駛室、吊臂與鏟斗 */
export function Excavator({ className }: { className?: string }) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.8"
      strokeLinecap="round"
      strokeLinejoin="round"
      className={className}
      aria-hidden="true"
    >
      <rect x="2" y="17" width="12" height="4" rx="2" />
      <path d="M4 17v-3h8v3" />
      <path d="M5 14V9h4l2 3v2" />
      <path d="M9 12 14 5l4 3" />
      <path d="M18 8l2.5 6h-3.5z" />
    </svg>
  );
}
