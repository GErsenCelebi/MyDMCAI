const isBuild = process.env.NEXT_BUILD === 'true' || process.env.NODE_ENV === 'production' || process.argv.some(arg => arg.includes('build'));

/** @type {import('next').NextConfig} */
const nextConfig = {
  allowedDevOrigins: ['127.0.0.1', 'localhost'],
  images: { unoptimized: true }
};

if (isBuild) {
  nextConfig.output = 'export';
} else {
  nextConfig.rewrites = async () => [
    {
      source: '/api/:path*',
      destination: 'http://localhost:8101/api/:path*'
    },
    {
      source: '/uploads/:path*',
      destination: 'http://localhost:8101/uploads/:path*'
    },
    {
      source: '/platform/login',
      destination: '/login'
    },
    {
      source: '/:slug((?!api|_next|uploads|platform|login|dashboard|projects|tours|tour-calendar|master-data|finance|bookings|settings|my-dashboard|reports|audit-logs|guide)[^/]+)/login',
      destination: '/login'
    }
  ];
}

module.exports = nextConfig;
