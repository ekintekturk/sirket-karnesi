import { strings } from '../../shared/strings.tr';

const { noAccess } = strings.quotes;

/** Viewer (R6, AC-8): the page says so and leads back to the scorecard. */
export function NoAccess() {
  return (
    <section className="panel panel-empty" aria-labelledby="erisim-yok">
      <h2 id="erisim-yok">{noAccess.title}</h2>
      <p>{noAccess.text}</p>
      <a className="secondary" href="#/">
        {noAccess.back}
      </a>
    </section>
  );
}
