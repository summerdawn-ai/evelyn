// Each dashboard template has one root element. Return a fresh copy for each use.
export function template<T extends Element = HTMLElement>(id: string): T {
    const source = document.querySelector<HTMLTemplateElement>(`template#${id}`)!;
    return document.importNode(source.content.firstElementChild!, true) as T;
}
