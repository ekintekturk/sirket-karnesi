/**
 * A page for an address that leads nowhere the caller may go (spec 0008, R11): the same words for a
 * record that does not exist and one the caller may not see, so nothing leaks.
 */
export function NotFound({
  title,
  text,
  backHref,
  backLabel,
}: {
  title: string;
  text: string;
  backHref: string;
  backLabel: string;
}) {
  return (
    <section className="panel panel-empty" aria-labelledby="bulunamadi">
      <h2 id="bulunamadi">{title}</h2>
      <p>{text}</p>
      <a className="secondary" href={backHref}>
        {backLabel}
      </a>
    </section>
  );
}
