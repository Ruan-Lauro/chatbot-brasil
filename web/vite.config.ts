/// <reference types="vitest/config" />
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";

// Desenvolvimento: `npm run dev` (http://localhost:5173) repassa /api para a API em http://localhost:5029.
// Publicação: `npm run build` gera a tela dentro do wwwroot da API, que serve tudo num endereço só.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    proxy: { "/api": "http://localhost:5029" },
  },
  build: {
    outDir: "../src/Chatbot.Api/wwwroot",
    emptyOutDir: true,
  },
  test: {
    environment: "jsdom",
    setupFiles: "./src/testes/setup.ts",
  },
});
