export function describeDevice(agent: string | null, fallback: string) {
  const value = agent?.trim() ?? '';
  const mobile = /Android|iPhone|iPad|Mobile/i.test(value);
  const icon = mobile ? '📱' : '💻';
  if (!value.includes('Mozilla/')) return { icon, label: value || fallback };
  const os = /Android/.test(value)
    ? 'Android'
    : /iPhone/.test(value)
      ? 'iPhone'
      : /iPad/.test(value)
        ? 'iPad'
        : /Windows/.test(value)
          ? 'Windows'
          : /Macintosh/.test(value)
            ? 'macOS'
            : /CrOS/.test(value)
              ? 'ChromeOS'
              : /Linux/.test(value)
                ? 'Linux'
                : null;
  const browsers = [
    ['Edge', /Edg(?:A|iOS)?\/(\d+)/],
    ['Opera', /OPR\/(\d+)/],
    ['Samsung Internet', /SamsungBrowser\/(\d+)/],
    ['Firefox', /(?:Firefox|FxiOS)\/(\d+)/],
    ['Chrome', /(?:Chrome|CriOS)\/(\d+)/],
    ['Safari', /Version\/(\d+).*Safari/],
  ] as const;
  let browser = '';
  for (const [name, pattern] of browsers) {
    const version = pattern.exec(value)?.[1];
    if (version) {
      browser = name + ' ' + version;
      break;
    }
  }
  return { icon, label: [os, browser].filter(Boolean).join(' · ') || fallback };
}
