import { defineConfig } from '@playwright/test';
import * as fs from 'fs';
import * as path from 'path';

function findInstalledChromium(): string | undefined {
  const localAppData = process.env.LOCALAPPDATA || '';
  const candidates = [
    path.join(localAppData, 'ms-playwright', 'chromium-1228', 'chrome-win64', 'chrome.exe'),
    path.join(localAppData, 'ms-playwright', 'chromium-1228', 'chrome-win', 'chrome.exe'),
    path.join(localAppData, 'ms-playwright', 'chromium-1217', 'chrome-win64', 'chrome.exe'),
    path.join(localAppData, 'ms-playwright', 'chromium-1217', 'chrome-win', 'chrome.exe'),
    path.join(localAppData, 'ms-playwright', 'chromium-1208', 'chrome-win64', 'chrome.exe'),
    path.join(localAppData, 'ms-playwright', 'chromium-1208', 'chrome-win', 'chrome.exe'),
  ];
  return candidates.find((p) => fs.existsSync(p));
}

const executablePath = findInstalledChromium();

export default defineConfig({
  testDir: '.',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [['list']],
  use: {
    baseURL: process.env.BASE_URL || 'http://localhost:8101',
    headless: true,
    launchOptions: executablePath ? { executablePath } : undefined,
    trace: 'retain-on-failure',
  },
});
