import { globalIgnores } from 'eslint/config'
import { defineConfigWithVueTs, vueTsConfigs } from '@vue/eslint-config-typescript'
import pluginVue from 'eslint-plugin-vue'

// To allow more languages other than `ts` in `.vue` files, uncomment the following lines:
// import { configureVueProject } from '@vue/eslint-config-typescript'
// configureVueProject({ scriptLangs: ['ts', 'tsx'] })
// More info at https://github.com/vuejs/eslint-config-typescript/#advanced-setup

export default defineConfigWithVueTs(
  {
    name: 'app/files-to-lint',
    files: ['**/*.{vue,ts,mts,tsx}'],
  },

  // Build output and locally generated reports are not source code.
  globalIgnores([
    '**/dist/**',
    '**/dev-dist/**',
    '**/dist-ssr/**',
    '**/coverage/**',
    '**/.unlighthouse/**',
    '**/.wrangler/**',
  ]),

  ...pluginVue.configs['flat/essential'],
  vueTsConfigs.recommended,

  {
    // App-shell components used once per layout; renaming them would ripple through every layout.
    name: 'app/single-word-layout-components',
    files: ['src/app/components/Header.vue', 'src/app/components/Sidebar.vue'],
    rules: { 'vue/multi-word-component-names': 'off' },
  },
)
