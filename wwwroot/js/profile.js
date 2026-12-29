// Phone photos are large, so they are cut to a small square first. This also drops the place and time stored in them.
// Null when nothing was picked, "" when the file isn't a picture the browser can read.
export async function readPhoto(input, size) {
    const file = input.files[0];
    input.value = "";
    if (!file) return null;

    let picture;
    try { picture = await createImageBitmap(file); } catch { return ""; }
    const side = Math.min(picture.width, picture.height);
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = size;
    const paper = canvas.getContext("2d");
    paper.fillStyle = "#fff";
    paper.fillRect(0, 0, size, size);
    paper.drawImage(picture, (picture.width - side) / 2, (picture.height - side) / 2, side, side, 0, 0, size, size);
    picture.close();
    return canvas.toDataURL("image/jpeg", 0.85);
}
