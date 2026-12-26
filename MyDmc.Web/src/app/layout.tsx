import type { Metadata } from 'next'
import './globals.css'
import AppLayout from '@/components/AppLayout'
import { ThemeProvider } from '@/context/ThemeContext'
import { AuthProvider } from '@/context/AuthContext'
import { FeatureFlagsProvider } from '@/context/FeatureFlagsContext'
import { TenantBootstrapProvider } from '@/context/TenantBootstrapContext'

const inter = { className: 'font-sans' }

export const metadata: Metadata = {
  title: 'MyDMC.ai',
  description: 'AI-Powered Multi-Tenant Destination Management Platform',
  icons: {
    icon: '/mydmc-logo.svg'
  }
}

export default function RootLayout({
  children,
}: {
  children: React.ReactNode
}) {
  return (
    <html lang="en" translate="no" className="notranslate" suppressHydrationWarning>
      <head>
        <meta name="google" content="notranslate" />
      </head>
      <body suppressHydrationWarning className={`${inter.className} print:block print:h-auto print:overflow-visible print:bg-white`}>
        <TenantBootstrapProvider>
          <ThemeProvider>
            <AuthProvider>
              <FeatureFlagsProvider>
                <AppLayout>{children}</AppLayout>
              </FeatureFlagsProvider>
            </AuthProvider>
          </ThemeProvider>
        </TenantBootstrapProvider>
      </body>
    </html>
  )
}
