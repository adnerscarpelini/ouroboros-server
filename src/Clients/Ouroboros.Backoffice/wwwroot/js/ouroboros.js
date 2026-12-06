// Tema claro/escuro. Carregado no <head>, de forma síncrona, para aplicar o tema antes da
// primeira pintura (sem flash). A preferência fica só no navegador (localStorage), sem cookie nem servidor.
(() => {
    const storageKey = "ouroboros-theme";
    const root = document.documentElement;
    const lightQuery = window.matchMedia("(prefers-color-scheme: light)");

    const stored = () => {
        try {
            const value = window.localStorage.getItem(storageKey);
            return value === "light" || value === "dark" ? value : null;
        } catch {
            return null;
        }
    };

    const apply = (theme) => {
        root.dataset.theme = theme;
        root.style.colorScheme = theme;
        // Cor da barra do navegador no celular acompanha o tema.
        document.querySelector('meta[name="theme-color"]')?.setAttribute("content", theme === "light" ? "#fafafa" : "#09090b");
    };

    apply(stored() ?? (lightQuery.matches ? "light" : "dark"));

    // Sem escolha explícita, acompanha a mudança do sistema.
    lightQuery.addEventListener("change", (event) => {
        if (!stored()) {
            apply(event.matches ? "light" : "dark");
        }
    });

    window.ouroboros = {
        theme: {
            get: () => root.dataset.theme,
            set: (theme) => {
                apply(theme);
                try {
                    window.localStorage.setItem(storageKey, theme);
                } catch {
                    // Armazenamento indisponível (janela privada, bloqueio): o tema vale só nesta página.
                }
            },
        },
        // Copia o texto de um elemento já exibido (o secret de um integrador, por exemplo). O valor é lido do DOM, não
        // recebido como argumento, e não é guardado em variável, storage nem log.
        clipboard: {
            copyText: async (element) => {
                try {
                    await navigator.clipboard.writeText(element.textContent.trim());
                    return true;
                } catch {
                    return false;
                }
            },
        },
    };
})();
