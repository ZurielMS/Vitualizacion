/** @type {import('tailwindcss').Config} */
export default {
  darkMode: 'class',
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      fontFamily: {
        sans: ['Inter', 'ui-sans-serif', 'system-ui', '-apple-system', 'Segoe UI', 'Roboto', 'sans-serif'],
        mono: ['JetBrains Mono', 'ui-monospace', 'SFMono-Regular', 'Menlo', 'Monaco', 'Consolas', 'monospace'],
      },
      colors: {
        brand: {
          50: '#eff6ff',
          100: '#dbeafe',
          200: '#bfdbfe',
          400: '#60a5fa',
          500: '#3b82f6',
          600: '#2563eb',
          700: '#1d4ed8',
          900: '#1e3a8a',
        },
        ic: {
          bg: 'var(--ic-bg)',
          surface: 'var(--ic-surface)',
          card: 'var(--ic-card)',
          elevated: 'var(--ic-elevated)',
          border: 'var(--ic-border)',
          text: 'var(--ic-text)',
          muted: 'var(--ic-muted)',
        },
        semantic: {
          success: '#10B981',
          warning: '#F59E0B',
          danger: '#EF4444',
          info: '#3B82F6',
        },
      },
      boxShadow: {
        card: '0 1px 2px 0 rgba(0, 0, 0, 0.18), 0 8px 24px -12px rgba(2, 6, 23, 0.45)',
        glow: '0 0 0 1px rgba(59, 130, 246, 0.25), 0 10px 28px -10px rgba(59, 130, 246, 0.3)',
      },
    },
  },
  plugins: [],
};
