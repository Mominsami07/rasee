import { createApp } from 'vue'
import { createPinia } from 'pinia'
import App from './App.vue'
import { createAppRouter } from './router'
import { useThemeStore } from './stores/theme'
import './style.css'

const app = createApp(App)
const pinia = createPinia()

app.use(pinia)
// Apply <html data-theme> before the first render (no flash of the default theme).
useThemeStore(pinia)
app.use(createAppRouter())

app.mount('#app')
