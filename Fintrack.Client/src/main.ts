import { createApp } from 'vue'
import { createPinia } from 'pinia'
import App from './App.vue'
import router from './router'
import './assets/main.css'
import { applyUpdateWhenSafe, isSafeToReload, startAppUpdates } from './shared/pwa/appUpdate'

const app = createApp(App)

app.use(createPinia())
app.use(router)

app.mount('#app')

// Keep the installed app current without asking: a new version is applied as soon as it is found,
// or right after the user leaves a form, where a reload would discard what they typed.
startAppUpdates({ canReloadNow: () => isSafeToReload(router.currentRoute.value) })
router.afterEach(() => {
  void applyUpdateWhenSafe()
})
