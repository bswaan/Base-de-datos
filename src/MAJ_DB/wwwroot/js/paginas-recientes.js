
(function () {
    const STORAGE_KEY = "MAJ_DB_PaginasRecientes";
    const MAX_PAGES = 5;

    function obtenerNombrePagina(ruta) {
        if (ruta === "/Home/Index" || ruta === "/") {
            return "Panel principal";
        }

        if (ruta === "/Servidores/Index") {
            return "Servidores";
        }

        if (ruta.startsWith("/BasesDatos/Index")) {
            return "Bases de datos";
        }

        if (ruta.startsWith("/Consultas")) {
            return "Consultas optimizadas";
        }

        return null;
    }

    function obtenerRecientes() {
        try {
            const datos = JSON.parse(
                localStorage.getItem(STORAGE_KEY) || "[]"
            );

            return Array.isArray(datos) ? datos : [];
        } catch {
            return [];
        }
    }

       function registrarPagina() {
    let ruta = window.location.pathname;

    // Unificar las dos rutas del panel principal.
    if (ruta === "/") {
        ruta = "/Home/Index";
    }

    const nombre = obtenerNombrePagina(ruta);

    if (!nombre) return;

    let recientes = obtenerRecientes();

    recientes = recientes.filter(
        pagina => pagina.url !== ruta
    );

    recientes.unshift({
        nombre: nombre,
        url: ruta,
        fecha: new Date().toLocaleString("es-MX")
    });

    recientes = recientes.slice(0, MAX_PAGES);

    localStorage.setItem(
        STORAGE_KEY,
        JSON.stringify(recientes)
    );
}


    function mostrarRecientes() {
        const ruta = window.location.pathname;

        if (ruta !== "/" && ruta !== "/Home/Index") return;

        const contenido = document.querySelector(".main-content");

        if (!contenido) return;

        const seccion = document.createElement("section");
        seccion.className = "recent-section";

        const titulo = document.createElement("h2");
        titulo.textContent = "Páginas recientes";

        const descripcion = document.createElement("p");
        descripcion.textContent = "Últimas cinco páginas visitadas.";

        const lista = document.createElement("div");
        lista.className = "recent-pages";

        seccion.appendChild(titulo);
        seccion.appendChild(descripcion);
        seccion.appendChild(lista);

const encabezado = contenido.querySelector("header");

if (encabezado) {
    encabezado.insertAdjacentElement("afterend", seccion);
} else {
    contenido.prepend(seccion);
}
        const recientes = obtenerRecientes();

        if (recientes.length === 0) {
            lista.textContent = "Aún no hay páginas recientes.";
            return;
        }

        recientes.forEach(pagina => {
            const enlace = document.createElement("a");
            enlace.href = pagina.url;
            enlace.className = "recent-page";

            const nombre = document.createElement("strong");
            nombre.textContent = pagina.nombre;

            const fecha = document.createElement("small");
            fecha.textContent = "Visitada: " + pagina.fecha;

            enlace.appendChild(nombre);
            enlace.appendChild(fecha);

            lista.appendChild(enlace);
        });
    }

    function agregarEstilos() {
        const estilos = document.createElement("style");

        estilos.textContent = `
            .recent-section {
                margin: 25px 0;
                padding: 20px;
                background: white;
                border-radius: 12px;
            }

            .recent-pages {
                display: grid;
                grid-template-columns:
                    repeat(auto-fit, minmax(180px, 1fr));
                gap: 15px;
                margin-top: 15px;
            }

            .recent-page {
                display: flex;
                flex-direction: column;
                gap: 8px;
                padding: 15px;
                border: 1px solid #C8D4DF;
                border-radius: 10px;
                color: #315B9B;
                text-decoration: none;
            }

            .recent-page:hover {
                background: #F4F8FF;
            }

            .recent-page small {
                color: #777;
                font-size: 12px;
            }
        `;

        document.head.appendChild(estilos);
    }

    registrarPagina();
    agregarEstilos();
    mostrarRecientes();
})();
