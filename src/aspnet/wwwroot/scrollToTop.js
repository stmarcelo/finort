window.finortScrollToTopInterop = {
    // Registro por instância: cada página com o botão tem seu próprio id e o
    // remove ao sair, sem derrubar as demais nem depender de script inline.
    callbacks: {},
    nextId: 1,
    listenerAdded: false,
    limiar: 100,

    init: function (dotNetRef) {
        const id = this.nextId++;
        this.callbacks[id] = dotNetRef;

        if (!this.listenerAdded) {
            this.listenerAdded = true;
            window.addEventListener('scroll', function () {
                const interop = window.finortScrollToTopInterop;
                const visivel = window.scrollY > interop.limiar;
                Object.keys(interop.callbacks).forEach(function (chave) {
                    interop.callbacks[chave]
                        .invokeMethodAsync('OnScrollChanged', visivel)
                        .catch(function () { });
                });
            });
        }

        dotNetRef
            .invokeMethodAsync('OnScrollChanged', window.scrollY > this.limiar)
            .catch(function () { });

        return id;
    },

    dispose: function (id) {
        delete this.callbacks[id];
    }
};
