# 🧪 AI Lab Showcase & Prompt Optimizer

這是一個全方位的 AI 實驗平台，旨在展示現代 AI 應用開發的最佳實踐。本專案整合了多種 AI Agent 應用場景，並最新加入 **Prompt Optimizer (提示詞優化器)**。

![AI Lab Dashboard](https://github.com/user-attachments/assets/placeholder)

## 🚀 核心功能模組

### 1. 🧪 Prompt 實驗室 (Prompt Lab) - *New!*
專為 Prompt Engineering 設計的強大測試與優化平台。
- **智慧優化模式 (Smart Optimization)**：
    - 自動迭代優化 Prompt，利用 AI 進行雙維度評分 (穩定性 & 正確性)。
    - **Prompt Repetition**: 內建 Google DeepMind 研究發現的重複提示詞策略。
    - **💰 成本 ROI 儀表板**: 自動追蹤 Token 用量，計算優化前後的「有效成功單次成本」，量化優化價值。
- **A/B 測試模式**：同時比較多個 Prompt 版本的效能、準確率與延遲。

### 2. 🔍 Research Agent (AI 研究員)
自主網路搜尋與資訊彙整 Agent。
- 能夠理解複雜問題，自動拆解為多個搜尋關鍵字。
- 整合 **Google Search API** 獲取即時資訊。
- 自動瀏覽網頁內容，摘要重點，並附上來源引用 (Citations)。

### 3. 🧭 Plan Agent (規劃代理)
展示 AI 的長程規劃與任務拆解能力。
- 針對複雜目標 (如 "規劃三天兩夜東京旅遊") 自動生成結構化計畫。
- 支援分層任務拆解與執行步驟建議。

### 4. 💬 Chat (智慧對話)
基礎的 AI 對話介面，展示流暢的串流 (Streaming) 回應體驗。
- 支援 markdown 渲染、程式碼區塊顯示。
- 可切換不同後端模型 (Azure OpenAI / OpenAI)。

---

## 🛠️ 技術架構
- **Frontend**: Blazor Server (.NET 10) - 採用 InteractiveServer 渲染模式提供即時互動。
- **AI Core**: 
  - `Microsoft.SemanticKernel` / `Azure.AI.OpenAI`
  - 支援多模型切換架構 (`PromptLabService`, `AgenticChatService`)
- **Evaluation**: 專屬的 `PromptEvaluationService` 使用獨立 AI 模型進行客觀評分。
- **UI/UX**: 現代化 Dark Theme 設計，響應式排版。

## 📦 如何開始

1. **設定 API Key**
   複製 `appsettings.template.json` 為 `appsettings.json` 並填入 Config：
   ```json
   "AiModel": {
     "Provider": "OpenAI",
     "OpenAI": {
       "ApiKey": "sk-...",
       "Model": "gpt-4o-mini"
     }
   }
   ```

2. **執行專案**
   ```bash
   dotnet run
   ```

3. **使用功能**
   - **Prompt Lab**: `/prompt-lab`
   - **Research**: `/research`
   - **Chat**: `/chat`

## 📚 參考文獻
- [Prompt Repetition: A Simple Method to Improve Instructions Adherence](https://arxiv.org/abs/2402.10200)

---
*Created by Antigravity Agent*
