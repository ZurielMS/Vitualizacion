export function BrandLogo({ compact = false }: { compact?: boolean }) {
  return (
    <div className="flex items-center gap-3 min-w-0">
      <div className="relative flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-gradient-to-br from-[#3B82F6] to-[#1D4ED8] text-white shadow-glow">
        <svg
          viewBox="0 0 24 24"
          fill="none"
          aria-hidden="true"
          className="h-5 w-5"
        >
          <path
            d="M12 2.75L20 7.25V16.75L12 21.25L4 16.75V7.25L12 2.75Z"
            stroke="currentColor"
            strokeWidth="1.8"
            strokeLinejoin="round"
          />
          <path
            d="M12 7.5V16.5M8 10L12 7.5L16 10M8 14L12 16.5L16 14"
            stroke="currentColor"
            strokeWidth="1.75"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
        </svg>
        <span className="absolute -bottom-0.5 -right-0.5 h-2.5 w-2.5 rounded-full border-2 border-[var(--ic-surface)] bg-[#10B981]" />
      </div>

      {!compact && (
        <div className="min-w-0 leading-tight">
          <div className="flex items-center gap-1.5">
            <span className="truncate text-[15px] font-bold tracking-tight text-[var(--ic-text)]">
              InfraControl
            </span>
            <span className="rounded border border-[#3B82F6]/30 bg-[#3B82F6]/15 px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wider text-[#60A5FA]">
              24/7
            </span>
          </div>
          <p className="truncate text-[11px] font-medium text-[var(--ic-muted)]">
            Infrastructure Control Center
          </p>
        </div>
      )}
    </div>
  );
}
