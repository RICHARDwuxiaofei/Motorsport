import { defineConfig } from 'vite'

export default defineConfig({
  // Kestrel serves this bundle. Avoid embedded fonts and a second, less restricted API origin.
  build: {
    sourcemap: false,
    target: 'es2022',
    assetsInlineLimit: 0,
    rolldownOptions: {
      onwarn(warning, next) {
        // This is an entirely client-rendered SPA. Lucide's RSC directive is redundant here.
        if (warning.code === 'MODULE_LEVEL_DIRECTIVE' && warning.message.includes('use client') &&
            (warning.id ?? warning.message).includes('lucide-react')) return
        next(warning)
      }
    }
  }
})
